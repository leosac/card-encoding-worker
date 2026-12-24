using Leosac.CredentialProvisioning.Core.Models;
using Leosac.CredentialProvisioning.Encoding.Key;
using Leosac.CredentialProvisioning.Encoding.LLA;
using Leosac.CredentialProvisioning.Server.Contracts.Models;
using Leosac.CredentialProvisioning.Server.Shared;
using Leosac.ServerHelper;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.SignalR;
using Microsoft.Extensions.Hosting.WindowsServices;
using Microsoft.IdentityModel.Tokens;
using Microsoft.OpenApi;
using Microsoft.Extensions.Configuration;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Leosac.CredentialProvisioning.Encoding.Worker.Server
{
    class Program
    {
        private const string ReaderHubPath = "/reader";
        private const string DefaultJwtKey = "this is the secret key for the jwt, it must be kept secure";
        private const string DefaultCompletionJwtKey = "this is the secret key for the completion jwt, it must be kept secure and only shared with the service provider server";

        private static bool IsValidApiKey(string? provided, string? expected)
        {
            if (string.IsNullOrEmpty(expected))
            {
                // Authentication is disabled, keep issuing tokens for clients that always authenticate first
                return string.IsNullOrEmpty(provided);
            }
            if (string.IsNullOrEmpty(provided))
            {
                return false;
            }
            return CryptographicOperations.FixedTimeEquals(System.Text.Encoding.UTF8.GetBytes(provided), System.Text.Encoding.UTF8.GetBytes(expected));
        }

        static void Main(string[] args)
        {
            // HSM check in a child process (see HsmCheck): nothing else of the worker starts
            if (args.Length > 0 && args[0] == HsmCheck.Argument)
            {
                Environment.Exit(HsmCheck.RunChild());
                return;
            }
            var isService = WindowsServiceHelpers.IsWindowsService();
            var builder = WebApplication.CreateBuilder(args);

            if (isService && OperatingSystem.IsWindows())
            {
                builder.Logging.AddEventLog(settings =>
                {
                    if (OperatingSystem.IsWindows() && string.IsNullOrEmpty(settings.SourceName))
                        settings.SourceName = builder.Environment.ApplicationName;
                });
            }

            string envName = builder.Environment.EnvironmentName;
            string? osName = null;
            if (OperatingSystem.IsWindows())
                osName = "Windows";
            else if (OperatingSystem.IsLinux())
                osName = "Linux";
            if (!string.IsNullOrEmpty(envName) && !string.IsNullOrEmpty(osName))
                AddOsSpecificSettings(builder.Configuration, $"appsettings.{envName}.{osName}.json");

            var optionsSetup = new OptionsSetup(builder.Configuration);
            builder.Services.ConfigureOptions(optionsSetup);
            builder.Services.AddSignalR().AddJsonProtocol(options =>
            {
                options.PayloadSerializerOptions.Converters.Add(new EnumWithFlagsJsonConverterFactory(JsonNamingPolicy.CamelCase));
                options.PayloadSerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            });
            builder.Services.AddProblemDetails();
            var corsOrigins = builder.Configuration.GetSection("Cors:Origins").Get<string[]>();
            builder.Services.AddCors(cors => cors.AddDefaultPolicy(policy =>
            {
                if (corsOrigins == null || corsOrigins.Length == 0)
                    policy.AllowAnyOrigin();
                else
                    policy.WithOrigins(corsOrigins);
                policy.AllowAnyMethod().AllowAnyHeader();
            }));

            builder.Host.UseWindowsService();
            builder.Host.UseSystemd();

            var options = new Options();
            optionsSetup.Configure(options);

            if (isService)
            {
                RunWorkerServer(builder, options);
            }
            else
            {
                // Simple command-line parsing
                var boundOptions = options;
                for (int i = 0; i < args.Length; i++)
                {
                    var a = args[i];
                    switch (a)
                    {
                        case "--template-repository":
                            if (i + 1 < args.Length) boundOptions.TemplateRepository = args[++i];
                            break;
                        case "--keystore":
                            if (i + 1 < args.Length) boundOptions.KeyStore = args[++i];
                            break;
                        case "--management-api":
                            if (i + 1 < args.Length && bool.TryParse(args[i + 1], out var m)) { boundOptions.ManagementApi = m; ++i; }
                            else { boundOptions.ManagementApi = true; }
                            break;
                        case "--api-key":
                            if (i + 1 < args.Length) boundOptions.APIKey = args[++i];
                            break;
                        case "--api-key-file":
                            if (i + 1 < args.Length) boundOptions.APIKeyFile = args[++i];
                            break;
                        case "--integrity-key":
                            if (i + 1 < args.Length) boundOptions.DataIntegrityKey = args[++i];
                            break;
                        case "--integrity-key-file":
                            if (i + 1 < args.Length) boundOptions.DataIntegrityKeyFile = args[++i];
                            break;
                        case "--reader-type":
                            if (i + 1 < args.Length && Enum.TryParse<ReaderType>(args[i + 1], true, out var rt)) { boundOptions.ReaderType = rt; ++i; }
                            break;
                        case "--reader-contactless":
                            if (i + 1 < args.Length) boundOptions.ContactlessReader = args[++i];
                            break;
                        case "--reader-sam":
                            if (i + 1 < args.Length) boundOptions.SAMReader = args[++i];
                            break;
                        case "--pkcs11-library":
                            if (i + 1 < args.Length) boundOptions.PKCS11Library = args[++i];
                            break;
                        case "--pkcs11-password":
                            if (i + 1 < args.Length) boundOptions.PKCS11Password = args[++i];
                            break;
                        case "--pkcs11-token-label":
                            if (i + 1 < args.Length) boundOptions.PKCS11TokenLabel = args[++i];
                            break;
                        case "--provisioning-server":
                            if (i + 1 < args.Length) boundOptions.Provisioning.Server = args[++i];
                            break;
                        case "--provisioning-token-file":
                            if (i + 1 < args.Length) boundOptions.Provisioning.TokenFile = args[++i];
                            break;
                        case "--provisioning-bundle":
                            if (i + 1 < args.Length) boundOptions.Provisioning.BundleFile = args[++i];
                            break;
                        default:
                            // ignore unknown
                            break;
                    }
                }

                RunWorkerServer(builder, boundOptions);
            }
        }

        /// <summary>
        /// Adds the OS specific settings file right after the other appsettings files, so that
        /// environment variables and command-line arguments still take precedence over it.
        /// </summary>
        private static void AddOsSpecificSettings(ConfigurationManager configuration, string path)
        {
            var sources = configuration.Sources;
            var insertAt = -1;
            for (var i = 0; i < sources.Count; ++i)
            {
                if (sources[i] is FileConfigurationSource fs && fs.Path != null && fs.Path.StartsWith("appsettings.", StringComparison.OrdinalIgnoreCase))
                {
                    insertAt = i + 1;
                }
            }

            configuration.AddJsonFile(path, optional: true, reloadOnChange: true);
            if (insertAt >= 0 && insertAt < sources.Count - 1)
            {
                var source = sources[^1];
                sources.RemoveAt(sources.Count - 1);
                sources.Insert(insertAt, source);
            }
        }

        /// <summary>
        /// Keeps the templates and keys in step with the team's bundle (pulled from the server, or a downloaded file), in the background
        /// from the start; null when provisioning is off. Keys of the bundle go to the key store, in memory only.
        /// </summary>
        private static Leosac.CredentialProvisioning.Worker.Provisioning.WorkerProvisioner<EncodingFragmentTemplateContent>? CreateProvisioner(
            WebApplication app, EncodingWorker worker, KeyProvider keystore, ProvisioningOptions options)
        {
            if (!options.IsEnabled)
            {
                return null;
            }
            if (!string.IsNullOrEmpty(options.Server) && !options.Server.StartsWith("https://", StringComparison.OrdinalIgnoreCase))
            {
                app.Logger.LogWarning("The provisioning server is not reached over HTTPS: the bundle carries key values.");
            }
            if (options.PublicKeys == null || options.PublicKeys.Length == 0)
            {
                app.Logger.LogWarning("No provisioning public key is pinned (Options:Provisioning:PublicKeys): bundle signatures are not checked.");
            }
            var jsonOptions = app.Services.GetRequiredService<Microsoft.Extensions.Options.IOptions<Microsoft.AspNetCore.Http.Json.JsonOptions>>().Value.SerializerOptions;
            var http = string.IsNullOrEmpty(options.Server) ? null : new HttpClient { Timeout = TimeSpan.FromSeconds(60) };
            var provisioner = new Leosac.CredentialProvisioning.Worker.Provisioning.WorkerProvisioner<EncodingFragmentTemplateContent>(worker, options,
                // Same reading as a template the server loads (LoadTemplate): polymorphic actions by `$type`
                json => JsonSerializer.Deserialize<EncodingFragmentTemplateContent>(json, jsonOptions),
                (keys, removed) =>
                {
                    foreach (var id in removed)
                    {
                        keystore.Remove(id);
                    }
                    foreach (var key in keys)
                    {
                        keystore.Add(key);
                    }
                },
                http,
                message => app.Logger.LogInformation("{Message}", message));
            app.Lifetime.ApplicationStarted.Register(() => _ = provisioner.RunAsync(app.Lifetime.ApplicationStopping));
            app.Logger.LogInformation("Provisioning from {Source}.", string.IsNullOrEmpty(options.Server) ? options.BundleFile : options.Server);
            return provisioner;
        }

        private static string ReadKeyFile(string path, string description)
        {
            if (!File.Exists(path))
            {
                throw new Exception(string.Format("The {0} file doesn't exist.", description));
            }
            return File.ReadAllText(path).Trim();
        }

        private static void RunWorkerServer(WebApplicationBuilder builder, Options options)
        {
            // Key files must be loaded before anything depends on the keys (authentication setup especially)
            if (!string.IsNullOrEmpty(options.APIKeyFile))
            {
                options.APIKey = ReadKeyFile(options.APIKeyFile, "API key");
            }
            if (!string.IsNullOrEmpty(options.DataIntegrityKeyFile))
            {
                options.DataIntegrityKey = ReadKeyFile(options.DataIntegrityKeyFile, "data integrity key");
            }
            if (!string.IsNullOrEmpty(options.Provisioning.TokenFile))
            {
                options.Provisioning.Token = ReadKeyFile(options.Provisioning.TokenFile, "provisioning token");
            }

            // Expose the final options (configuration + command-line + key files) to the services
            builder.Services.AddSingleton<Microsoft.Extensions.Options.IOptions<Options>>(Microsoft.Extensions.Options.Options.Create(options));

            builder.Services.AddEndpointsApiExplorer();
            builder.Services.AddSwaggerGen(c =>
            {
                c.SwaggerDoc("v1",
                    new OpenApiInfo
                    {
                        Title = "Leosac Card Encoding Worker API",
                        Version = "v1"
                    }
                );
                c.UseAllOfToExtendReferenceSchemas();
                c.UseAllOfForInheritance();
                c.UseOneOfForPolymorphism();
                c.SchemaFilter<ParameterizedValueSchemaFilter>();
                c.SelectDiscriminatorNameUsing((baseType) => "$type");
                c.SelectDiscriminatorValueUsing((subType) => PolymorphicTypeResolver.GetSubTypeDiscriminator(subType));
                c.CustomSchemaIds((type) => type.IsGenericType
                    ? $"{type.GetGenericTypeDefinition().Name.Split('`')[0]}Of{string.Join("And", type.GetGenericArguments().Select(t => t.Name))}"
                    : PolymorphicTypeResolver.GetSubTypeDiscriminator(type, false));
                c.AddSecurityDefinition("Bearer", new OpenApiSecurityScheme
                {
                    Description = "JWT Authorization header using the Bearer scheme. Example: \"Authorization: Bearer {token}\"",
                    Name = "Authorization",
                    In = ParameterLocation.Header,
                    Type = SecuritySchemeType.ApiKey
                });
                c.AddSecurityRequirement(document => new OpenApiSecurityRequirement
                {
                    [new OpenApiSecuritySchemeReference("Bearer", document)] = []
                });

                var xmlFile = $"{typeof(EncodingAction).Assembly.GetName().Name}.xml";
                var xmlPath = Path.Combine(AppContext.BaseDirectory, xmlFile);
                if (File.Exists(xmlPath))
                {
                    c.IncludeXmlComments(xmlPath);
                }
            });

            builder.Services.Configure<Microsoft.AspNetCore.Http.Json.JsonOptions>(options =>
            {
                options.SerializerOptions.TypeInfoResolver = new PolymorphicTypeResolver();
                options.SerializerOptions.Converters.Add(new EnumWithFlagsJsonConverterFactory(JsonNamingPolicy.CamelCase));
                options.SerializerOptions.Converters.Add(new JsonStringEnumConverter(JsonNamingPolicy.CamelCase));
            });

            bool requireAuth = false;
            if (!string.IsNullOrEmpty(options.APIKey))
            {
                requireAuth = true;
                builder.Services.AddAuthentication(o =>
                {
                    o.DefaultAuthenticateScheme = JwtBearerDefaults.AuthenticationScheme;
                    o.DefaultChallengeScheme = JwtBearerDefaults.AuthenticationScheme;
                }).AddJwtBearer(o =>
                {
                    o.TokenValidationParameters = new TokenValidationParameters()
                    {
                        ValidateIssuer = true,
                        ValidateAudience = false,
                        ValidateLifetime = true,
                        ValidateIssuerSigningKey = true,
                        ValidIssuer = options.JWT.Issuer,
                        IssuerSigningKey = new SymmetricSecurityKey(options.JWT.GetKey())
                    };

                    // We have to use the query string instead of headers because of limitations in Browser API...
                    // Hate that, as it is against best practice but there is no choice. We should also consider
                    // https://docs.microsoft.com/aspnet/core/signalr/security#access-token-logging
                    // when going into production.
                    o.Events = new JwtBearerEvents
                    {
                        OnMessageReceived = context =>
                        {
                            var accessToken = context.Request.Query["access_token"];
                            // Filter for hubs only
                            var path = context.HttpContext.Request.Path;
                            if (!string.IsNullOrEmpty(accessToken) && path.StartsWithSegments(ReaderHubPath))
                            {
                                context.Token = accessToken;
                            }
                            return Task.CompletedTask;
                        }
                    };
                });

                builder.Services.AddAuthorizationBuilder()
                    .AddDefaultPolicy("global", policy => {
                        policy.RequireAuthenticatedUser();
                        policy.RequireAssertion(context => !context.User.HasClaim(c => c.Type == "context"));
                    })
                    .AddPolicy("queue", policy => {
                        policy.RequireAuthenticatedUser();
                        policy.RequireAssertion(context =>
                        {
                            if (!context.User.HasClaim(c => c.Type == "context"))
                                return true;

                            var claimCtx = context.User.Claims.Where(c => c.Type == "context").FirstOrDefault();
                            if (context.Resource is HttpContext hctx)
                            {
                                object? itemId = null;
                                if (hctx.Request.RouteValues.TryGetValue("itemId", out itemId) && itemId != null)
                                {
                                    return claimCtx != null && claimCtx.Value == itemId.ToString();
                                }
                            }
                            else if (context.Resource is HubInvocationContext hictx)
                            {
                                return claimCtx != null && hictx.HubMethodArguments.Count >= 2 && claimCtx.Value == hictx.HubMethodArguments[1]?.ToString();
                            }

                            return false;
                        });
                    });
            }
            else
            {
                builder.Services.AddAuthorizationBuilder()
                    .AddDefaultPolicy("global", policy => {
                        policy.RequireAssertion(context => true);
                    })
                    .AddPolicy("queue", policy => {
                        policy.RequireAssertion(context => true);
                    });
            }

            KeyProvider? keystore = null;
            if (!string.IsNullOrEmpty(options.KeyStore))
            {
                if (!File.Exists(options.KeyStore))
                {
                    throw new Exception("The Key Store file doesn't exist.");
                }
                keystore = Newtonsoft.Json.JsonConvert.DeserializeObject<KeyProvider>(File.ReadAllText(options.KeyStore));
            }
            keystore ??= new KeyProvider();
            builder.Services.AddSingleton(keystore);
            builder.Services.AddSingleton<EncodingWorker>();
            var integrity = new WorkerCredentialDataIntegrity();
            if (!string.IsNullOrEmpty(options.DataIntegrityKey))
            {
                integrity.LoadPublicKey(options.DataIntegrityKey);
            }
            builder.Services.AddSingleton(integrity);
            builder.Services.AddScoped<LocalReader>();
            builder.Services.AddSingleton<ReaderMediator>();

            var app = builder.Build();

            if (!requireAuth)
            {
                app.Logger.LogWarning("No API key is configured: authentication is disabled and the API is open to anyone who can reach it.");
            }
            else if (options.JWT?.Key == DefaultJwtKey)
            {
                app.Logger.LogWarning("The JWT key is still the default one shipped with the application: anyone can forge tokens. Change Options:JWT:Key.");
            }
            if (options.CompletionJWT?.Key == DefaultCompletionJwtKey)
            {
                app.Logger.LogWarning("The completion JWT key is still the default one shipped with the application. Change Options:CompletionJWT:Key.");
            }

            app.UseCors();
            if (requireAuth)
            {
                app.UseAuthentication();
            }
            app.UseAuthorization();

            var worker = app.Services.GetRequiredService<EncodingWorker>();
            if (!string.IsNullOrEmpty(options.TemplateRepository))
            {
                if (!Directory.Exists(options.TemplateRepository))
                {
                    throw new Exception("The template repository folder doesn't exist.");
                }

                var files = Directory.GetFiles(options.TemplateRepository, "*.json");
                foreach (var file in files)
                {
                    var id = Path.GetFileNameWithoutExtension(file);
                    var content = Newtonsoft.Json.JsonConvert.DeserializeObject<EncodingFragmentTemplateContent>(File.ReadAllText(file));
                    if (content != null)
                    {
                        worker.LoadTemplate(id, content, ((DateTimeOffset)File.GetLastWriteTimeUtc(file)).ToUnixTimeSeconds());
                    }
                }
            }

            var provisioner = CreateProvisioner(app, worker, keystore, options.Provisioning);

            CredentialKeyExt.PKCS11Library = options.PKCS11Library;
            CredentialKeyExt.PKCS11Password = options.PKCS11Password;
            CredentialKeyExt.PKCS11Slot = options.PKCS11Slot;
            HsmStatus? hsmStatus = null;
            if (HsmCheck.IsConfigured(options))
            {
                // The token is chosen by its label: its slot number depends on the HSM
                hsmStatus = HsmCheck.Run(options, TimeSpan.FromSeconds(30));
                if (hsmStatus.Ok)
                {
                    CredentialKeyExt.PKCS11Slot = hsmStatus.SlotId;
                    app.Logger.LogInformation("HSM token {Label} found in slot {Slot}.", hsmStatus.TokenLabel, hsmStatus.SlotId);
                }
                else
                {
                    app.Logger.LogWarning("HSM not ready: {Message}", hsmStatus.Message);
                }
            }

            if (options.EnableSwagger.GetValueOrDefault(true))
            {
                app.UseSwagger();
                app.UseSwaggerUI();
            }

            //app.UseHttpsRedirection();

            if (options.CompletionJWT != null)
            {
                worker.SetupCompletionTokenJWT(options.CompletionJWT);
            }

            var jwtService = new JwtService(options.JWT);
            if (options.ManagementApi.GetValueOrDefault(true))
            {
                app.MapPost("/key", (CredentialKey key) =>
                {
                    keystore.Add(key);
                    return true;
                })
                .RequireAuthorization()
                .WithName("LoadKey").WithTags("key");

                app.MapPost("/keys", (CredentialKey[] keys) =>
                {
                    foreach (var key in keys)
                    {
                        keystore.Add(key);
                    }
                    return true;
                })
                .RequireAuthorization()
                .WithName("LoadKeys").WithTags("key");

                app.MapPost("/template", (EncodingFragmentTemplateContent template) =>
                {
                    var templateId = Guid.NewGuid().ToString();
                    worker.LoadTemplate(templateId, template);
                    return new ObjectIdResponse<string> { Id = templateId.ToString() };
                })
                .RequireAuthorization()
                .WithName("LoadTemplate").WithTags("template");

                app.MapPost("/template/{templateId}", (string templateId, EncodingFragmentTemplateContent template, [FromQuery] long? revision) =>
                {
                    worker.LoadTemplate(templateId, template, revision);
                    return new ObjectIdResponse<string> { Id = templateId };
                })
                .RequireAuthorization()
                .WithName("LoadTemplateWithId").WithTags("template");

                app.MapPost("/template/{templateId}/variant/{variantCode}", (string templateId, string variantCode, CredentialFragmentTemplateParameter[]? parameters) =>
                {
                    worker.LoadTemplateVariant(templateId, variantCode, parameters);
                    return new ObjectIdResponse<string> { Id = templateId };
                })
                .RequireAuthorization()
                .WithName("LoadTemplateVariant").WithTags("template");

                app.MapGet("/templates", () =>
                {
                    return worker.GetTemplates();
                })
                .RequireAuthorization()
                .WithName("GetTemplates").WithTags("template");

                app.MapGet("/template/{templateId}/check", (string templateId, [FromQuery] long? revision) =>
                {
                    return (worker.GetTemplate(templateId, revision) != null);
                })
                .RequireAuthorization()
                .WithName("CheckTemplate").WithTags("template");

                app.MapGet("/template/{templateId}/variant/{variantCode}/check", (string templateId, string variantCode) =>
                {
                    return (worker.GetTemplateVariantParameters(templateId, variantCode) != null);
                })
                .RequireAuthorization()
                .WithName("CheckTemplateVariant").WithTags("template");

                app.MapGet("/template/{templateId}/fields", (string templateId) =>
                {

                })
                .RequireAuthorization()
                .WithName("GetTemplateFields").WithTags("template");
            }

            if (provisioner != null)
            {
                // Read the bundle again soon (e.g. the server after a template or key change); 503 + Retry-After while busy in WhenIdle mode
                app.MapPost("/provisioning/sync", (HttpContext context) =>
                {
                    var answer = provisioner.RequestSync();
                    if (answer.Busy)
                    {
                        context.Response.Headers.RetryAfter = answer.RetryAfterSeconds.ToString(System.Globalization.CultureInfo.InvariantCulture);
                        return Results.StatusCode(StatusCodes.Status503ServiceUnavailable);
                    }
                    return Results.Accepted();
                })
                .RequireAuthorization()
                .WithName("SyncProvisioning").WithTags("provisioning");

                app.MapGet("/provisioning", () => provisioner.Status)
                .RequireAuthorization()
                .WithName("GetProvisioningStatus").WithTags("provisioning");
            }

            // State of the HSM (token, PIN accepted), checked again at most every 10 seconds; the slot found is kept for the keys
            var hsmLock = new object();
            app.MapGet("/hsm", () =>
            {
                lock (hsmLock)
                {
                    if (hsmStatus == null || DateTime.UtcNow - hsmStatus.CheckedUtc > TimeSpan.FromSeconds(10))
                    {
                        hsmStatus = HsmCheck.Run(options, TimeSpan.FromSeconds(30));
                        if (hsmStatus.Ok && options.PKCS11Slot == null)
                        {
                            CredentialKeyExt.PKCS11Slot = hsmStatus.SlotId;
                        }
                    }
                    return Results.Ok(hsmStatus);
                }
            })
            .RequireAuthorization()
            .WithName("GetHsmStatus").WithTags("hsm");

            app.MapGet("/", () =>
            {
                return Results.Ok(new { Message = "Leosac Card Encoding Worker instance" });
            })
            .AllowAnonymous()
            .WithName("Ping");

            app.MapPost("/auth", (AuthenticateWithAPIKeyRequest req) =>
            {
                var key = options.JWT?.GetKey();
                if (key != null && IsValidApiKey(req.ApiKey, options.APIKey))
                {
                    var claims = new List<Claim>(jwtService.CreateBaseClaims());
                    if (!string.IsNullOrEmpty(req.Application))
                        claims.Add(new Claim("application", req.Application));
                    if (req.Context != null)
                        claims.Add(new Claim("context", req.Context.ToString()!));

                    var token = jwtService.CreateToken([.. claims]);
                    return Results.Ok(new AuthenticationToken()
                    {
                        TokenValue = token,
                        Expiration = jwtService.GetExpirationDate(token)
                    });
                }

                return Results.Unauthorized();
            })
            .AllowAnonymous()
            .WithName("Authenticate").WithTags("authentication");

            app.MapPost("/template/{templateId}/queue", (string templateId, WorkerCredentialBase credential, [FromQuery]string? variantCode = null) =>
            {
                if (integrity.IsEnabled() && !integrity.Verify(credential))
                {
                    return Results.BadRequest("Invalid credential signature.");
                }
                var itemId = worker.Queue.Add(templateId, credential, variantCode);
                return Results.Ok(new ObjectIdResponse<string>() { Id = itemId });
            })
            .RequireAuthorization()
            .WithName("AddToQueue").WithTags("template", "queue");

            app.MapGet("/template/{templateId}/queue/{itemId}", (string templateId, string itemId) =>
            {
                var item = worker.Queue.Get(itemId);
                if (item == null)
                    return Results.NotFound();

                return Results.Ok(item.Credential);
            })
            .RequireAuthorization("queue")
            .WithName("GetFromQueue").WithTags("template", "queue");

            app.MapDelete("/template/{templateId}/queue/{itemId}", (string templateId, string itemId) =>
            {
                worker.Queue.Remove(itemId);
            })
            .RequireAuthorization("queue")
            .WithName("DeleteFromQueue").WithTags("template", "queue");

            if (options.ReaderType == ReaderType.Remote)
            {
                // Virtual LLA readers through a WebSocket channel
                app.MapHub<RemoteReaderHub>(ReaderHubPath);
            }
            else
            {
                app.MapPost("/template/{templateId}/queue/{itemId}/encode", async (string templateId, string itemId, ReaderMediator mediator, LocalReader localReader) =>
                {
                    var item = worker.Queue.Get(itemId);
                    if (item == null)
                        return Results.NotFound();

                    // Use local PC/SC resources
                    var processId = await mediator.EncodeFromQueue(item.TemplateId, itemId, localReader.Initialize);
                    if (string.IsNullOrEmpty(processId))
                        return Results.Problem("The encoding process cannot be started for this item.");

                    // The item is kept so its result can be retrieved, the worker schedules its removal once the process completes
                    return Results.Ok(processId);
                })
                .RequireAuthorization("queue")
                .WithName("Encode").WithTags("template", "queue", "encode");
            }

            app.Logger.LogInformation("App Setup completed, running...");

            app.Run();
        }
    }
}