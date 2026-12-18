using System.Globalization;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace Leosac.CredentialProvisioning.Encoding
{
    /// <summary>
    /// Represents either a literal value or the name of a template parameter to resolve.
    /// </summary>
    [JsonConverter(typeof(ParameterizedValueJsonConverterFactory))]
    public readonly struct ParameterizedValue<T> where T : struct, IConvertible
    {
        /// <summary>Gets the literal value, if this instance contains one.</summary>
        public T? Value { get; }

        /// <summary>Gets the template parameter name, if this instance references one.</summary>
        public string? ParameterName { get; }

        /// <summary>Creates a parameterized value containing a literal.</summary>
        public ParameterizedValue(T value)
        {
            Value = value;
            ParameterName = null;
        }

        /// <summary>Creates a parameterized value that resolves the named template parameter.</summary>
        public ParameterizedValue(string parameterName)
        {
            Value = null;
            ParameterName = parameterName;
        }

        /// <summary>Resolves this value from the supplied template parameters.</summary>
        /// <param name="parameters">Template parameter values keyed by name.</param>
        /// <returns>The literal or converted parameter value.</returns>
        /// <exception cref="EncodingException">The parameter is missing or cannot be converted.</exception>
        public T Resolve(IReadOnlyDictionary<string, object?> parameters)
        {
            if (ParameterName == null)
                return Value ?? default; // An unset value keeps the type default, as before parameterized values

            if (!parameters.TryGetValue(ParameterName, out var value) || value == null)
                throw new EncodingException($"Cannot resolve template parameter `{ParameterName}`.");

            if (value is JsonElement element)
                value = element.ValueKind == JsonValueKind.String ? element.GetString() : element.GetRawText();

            try
            {
                return (T)(Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture)
                    ?? throw new InvalidCastException("The template parameter conversion returned null."));
            }
            catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
            {
                throw new EncodingException($"Template parameter `{ParameterName}` has an invalid value for {typeof(T).Name}.", ex);
            }
        }

        /// <summary>Converts a resolved literal to its underlying value.</summary>
        /// <exception cref="InvalidOperationException">The instance references an unresolved parameter.</exception>
        public static implicit operator T(ParameterizedValue<T> value) => value.ParameterName == null ? value.Value ?? default : throw new InvalidOperationException("The parameterized value has not been resolved.");

        /// <summary>Converts a value to a literal parameterized value.</summary>
        public static implicit operator ParameterizedValue<T>(T value) => new(value);
    }

    /// <summary>Creates JSON converters for closed <see cref="ParameterizedValue{T}"/> types.</summary>
    public sealed class ParameterizedValueJsonConverterFactory : JsonConverterFactory
    {
        /// <inheritdoc />
        public override bool CanConvert(Type typeToConvert) => typeToConvert.IsGenericType && typeToConvert.GetGenericTypeDefinition() == typeof(ParameterizedValue<>);

        /// <inheritdoc />
        public override JsonConverter CreateConverter(Type typeToConvert, JsonSerializerOptions options)
        {
            var valueType = typeToConvert.GetGenericArguments()[0];
            return (JsonConverter)(Activator.CreateInstance(typeof(ParameterizedValueJsonConverter<>).MakeGenericType(valueType))
                ?? throw new InvalidOperationException($"Could not create a converter for {typeToConvert}."));
        }
    }

    internal sealed class ParameterizedValueJsonConverter<T> : JsonConverter<ParameterizedValue<T>> where T : struct, IConvertible
    {
        public override ParameterizedValue<T> Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            if (reader.TokenType == JsonTokenType.String)
            {
                var value = reader.GetString()!;
                if (value.StartsWith("${", StringComparison.Ordinal) && value.EndsWith('}'))
                    return new ParameterizedValue<T>(value[2..^1]);

                return new ParameterizedValue<T>(ConvertLiteral(value));
            }

            if (reader.TokenType == JsonTokenType.Number)
                return new ParameterizedValue<T>(ConvertLiteral(reader.GetDecimal()));

            throw new JsonException($"Expected a {typeof(T).Name} or a template parameter.");
        }

        private static T ConvertLiteral(object value)
        {
            try
            {
                return (T)Convert.ChangeType(value, typeof(T), CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is InvalidCastException or FormatException or OverflowException)
            {
                throw new JsonException($"`{value}` is not a valid {typeof(T).Name} value.", ex);
            }
        }

        public override void Write(Utf8JsonWriter writer, ParameterizedValue<T> value, JsonSerializerOptions options)
        {
            if (value.ParameterName != null)
                writer.WriteStringValue($"${{{value.ParameterName}}}");
            else
                JsonSerializer.Serialize(writer, value.Value ?? default, options);
        }
    }
}
