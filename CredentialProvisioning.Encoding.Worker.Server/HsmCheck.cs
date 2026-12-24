using System.Diagnostics;
using System.Text.Json;
using System.Text.Json.Serialization;
using Net.Pkcs11Interop.Common;
using Net.Pkcs11Interop.HighLevelAPI;

namespace Leosac.CredentialProvisioning.Encoding.Worker.Server
{
    /// <summary>State of the PKCS#11 HSM (GET /hsm), never the PIN.</summary>
    public sealed class HsmStatus
    {
        [JsonPropertyName("configured")]
        public bool Configured { get; set; }

        [JsonPropertyName("ok")]
        public bool Ok { get; set; }

        [JsonPropertyName("slotId")]
        public ulong? SlotId { get; set; }

        [JsonPropertyName("tokenLabel")]
        public string? TokenLabel { get; set; }

        /// <summary>Secret keys the session sees (key ids are what templates reference).</summary>
        [JsonPropertyName("secretKeys")]
        public int? SecretKeys { get; set; }

        [JsonPropertyName("message")]
        public string? Message { get; set; }

        [JsonPropertyName("checkedUtc")]
        public DateTime CheckedUtc { get; set; }
    }

    /// <summary>
    /// Opens a session on the HSM to find the token and check the PIN. Always in a child process of the worker (<c>--hsm-check</c>): a PKCS#11
    /// library is initialized once per process, and LibLogicalAccess uses it in the worker's own process; a check there could finalize it.
    /// </summary>
    public static class HsmCheck
    {
        public const string Argument = "--hsm-check";
        private const string LibraryVariable = "CPS_HSM_CHECK_LIBRARY";
        private const string PinVariable = "CPS_HSM_CHECK_PIN";
        private const string LabelVariable = "CPS_HSM_CHECK_TOKEN_LABEL";
        private const string SlotVariable = "CPS_HSM_CHECK_SLOT";
        private static readonly JsonSerializerOptions Json = new() { DefaultIgnoreCondition = JsonIgnoreCondition.WhenWritingNull };

        public static bool IsConfigured(Options options) => !string.IsNullOrWhiteSpace(options.PKCS11Library);

        /// <summary>Runs the check in a child process; the PIN goes through its environment, never its command line.</summary>
        public static HsmStatus Run(Options options, TimeSpan timeout)
        {
            if (!IsConfigured(options))
            {
                return new HsmStatus { Configured = false, CheckedUtc = DateTime.UtcNow };
            }
            try
            {
                var start = new ProcessStartInfo(Environment.ProcessPath!)
                {
                    RedirectStandardOutput = true,
                    RedirectStandardError = true,
                    UseShellExecute = false,
                };
                // The worker's own executable; under `dotnet <dll>` the entry assembly is passed first
                if (Path.GetFileNameWithoutExtension(Environment.ProcessPath!).Equals("dotnet", StringComparison.OrdinalIgnoreCase))
                {
                    start.ArgumentList.Add(typeof(HsmCheck).Assembly.Location);
                }
                start.ArgumentList.Add(Argument);
                start.Environment[LibraryVariable] = options.PKCS11Library;
                start.Environment[PinVariable] = options.PKCS11Password ?? "";
                start.Environment[LabelVariable] = options.PKCS11TokenLabel ?? "";
                start.Environment[SlotVariable] = options.PKCS11Slot?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "";
                using var process = Process.Start(start)!;
                var output = process.StandardOutput.ReadToEndAsync();
                if (!process.WaitForExit(timeout))
                {
                    process.Kill(true);
                    return Failed(options, "The HSM did not answer in time.");
                }
                var line = output.Result.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault(l => l.StartsWith('{'));
                return line == null ? Failed(options, $"The HSM check stopped (exit code {process.ExitCode}).")
                    : JsonSerializer.Deserialize<HsmStatus>(line, Json) ?? Failed(options, "Unreadable HSM check result.");
            }
            catch (Exception ex)
            {
                return Failed(options, ex.Message);
            }
        }

        private static HsmStatus Failed(Options options, string message)
            => new() { Configured = true, Ok = false, TokenLabel = options.PKCS11TokenLabel, SlotId = options.PKCS11Slot, Message = message, CheckedUtc = DateTime.UtcNow };

        /// <summary>The child process: one JSON line on the standard output, exit code 0 when the session is opened.</summary>
        public static int RunChild()
        {
            var status = Check(Environment.GetEnvironmentVariable(LibraryVariable) ?? "", Environment.GetEnvironmentVariable(PinVariable),
                Environment.GetEnvironmentVariable(LabelVariable), Environment.GetEnvironmentVariable(SlotVariable));
            Console.Out.WriteLine(JsonSerializer.Serialize(status, Json));
            return status.Ok ? 0 : 1;
        }

        /// <summary>
        /// Pkcs11Interop loads <c>libdl</c> on Linux, which recent glibc versions (2.34+, e.g. Ubuntu 24.04+) only provide as <c>libdl.so.2</c>
        /// (no development link in runtime images): resolved here, once.
        /// </summary>
        private static void ResolveLibdl()
        {
            if (!OperatingSystem.IsLinux())
            {
                return;
            }
            try
            {
                System.Runtime.InteropServices.NativeLibrary.SetDllImportResolver(typeof(Pkcs11InteropFactories).Assembly, (name, _, _) =>
                    name == "libdl" && System.Runtime.InteropServices.NativeLibrary.TryLoad("libdl.so.2", out var handle) ? handle : IntPtr.Zero);
            }
            catch (InvalidOperationException)
            {
                // Already set
            }
        }

        internal static HsmStatus Check(string library, string? pin, string? label, string? slotText)
        {
            ResolveLibdl();
            var status = new HsmStatus { Configured = true, TokenLabel = string.IsNullOrWhiteSpace(label) ? null : label.Trim(), CheckedUtc = DateTime.UtcNow };
            try
            {
                var factories = new Pkcs11InteropFactories();
                using var pkcs11 = factories.Pkcs11LibraryFactory.LoadPkcs11Library(factories, library, AppType.MultiThreaded);
                var slots = pkcs11.GetSlotList(SlotsType.WithTokenPresent);
                ISlot? slot;
                if (ulong.TryParse(slotText, System.Globalization.NumberStyles.Integer, System.Globalization.CultureInfo.InvariantCulture, out var slotId))
                {
                    slot = slots.FirstOrDefault(s => s.SlotId == slotId);
                }
                else if (status.TokenLabel != null)
                {
                    slot = slots.FirstOrDefault(s => s.GetTokenInfo().Label.Trim() == status.TokenLabel);
                }
                else
                {
                    slot = slots.FirstOrDefault();
                }
                if (slot == null)
                {
                    status.Message = status.TokenLabel != null ? $"No token labelled '{status.TokenLabel}' on this HSM." : "No token found on this HSM.";
                    return status;
                }
                status.SlotId = slot.SlotId;
                status.TokenLabel = slot.GetTokenInfo().Label.Trim();
                using var session = slot.OpenSession(SessionType.ReadOnly);
                if (!string.IsNullOrEmpty(pin))
                {
                    session.Login(CKU.CKU_USER, pin);
                }
                status.SecretKeys = session.FindAllObjects([factories.ObjectAttributeFactory.Create(CKA.CKA_CLASS, CKO.CKO_SECRET_KEY)]).Count;
                if (!string.IsNullOrEmpty(pin))
                {
                    session.Logout();
                }
                status.Ok = true;
            }
            catch (Pkcs11Exception ex)
            {
                // The PKCS#11 code only (e.g. CKR_PIN_INCORRECT), never the PIN
                status.Message = $"{ex.Method}: {ex.RV}";
            }
            catch (Exception ex)
            {
                status.Message = ex.Message;
            }
            return status;
        }
    }
}
