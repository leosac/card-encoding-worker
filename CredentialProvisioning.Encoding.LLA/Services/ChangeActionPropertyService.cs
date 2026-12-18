using Leosac.CredentialProvisioning.Core.Models;
using Leosac.CredentialProvisioning.Encoding.Key;
using System.Globalization;

namespace Leosac.CredentialProvisioning.Encoding.LLA.Services
{
    public class ChangeActionPropertyService : EncodingService<Encoding.Services.ChangeActionPropertyService>
    {
        public ChangeActionPropertyService(Encoding.Services.ChangeActionPropertyService properties) : base(properties)
        {

        }

        public override void Run(CardContext cardCtx, KeyProvider? keystore, CredentialFragmentTemplateParameter[]? parameters, EncodingAction currentAction)
        {
            if (string.IsNullOrEmpty(Properties.PropertyName))
                throw new EncodingException("PropertyName is undefined.");

            if (string.IsNullOrEmpty(Properties.SourceField) && string.IsNullOrEmpty(Properties.SourceProperty))
                throw new EncodingException("SourceField and SourceProperty are undefined.");

            var propInfo = currentAction.GetProperties().GetType().GetProperty(Properties.PropertyName);
            if (propInfo == null)
                throw new EncodingException("The property to update cannot be found.");

            string? v;
            if (!string.IsNullOrEmpty(Properties.SourceField))
            {
                if (cardCtx.Credential?.Data is not IDictionary<string, object> data)
                    throw new EncodingException("The credential data is undefined.");

                if (!data.ContainsKey(Properties.SourceField))
                    throw new EncodingException("The source data field cannot be found.");

                v = data[Properties.SourceField]?.ToString();
            }
            else
            {
                if (parameters == null)
                    throw new EncodingException("The template parameters are undefined.");

                var prop = parameters.SingleOrDefault(p => p.Name == Properties.SourceProperty) ?? throw new EncodingException("The template property cannot be found.");
                v = prop.Value?.ToString();
            }

            object? converted;
            if (v == null)
            {
                if (propInfo.PropertyType.IsValueType && Nullable.GetUnderlyingType(propInfo.PropertyType) == null)
                    throw new EncodingException(string.Format("The source value for property `{0}` is null.", Properties.PropertyName));
                converted = null;
            }
            else
            {
                converted = ConvertValue(v, propInfo.PropertyType);
            }

            propInfo.SetValue(currentAction.GetProperties(), converted);
        }

        /// <summary>
        /// Convert a source value to the targeted property type, failing instead of silently using a default value.
        /// </summary>
        private object? ConvertValue(string value, Type targetType)
        {
            var underlying = Nullable.GetUnderlyingType(targetType);
            if (underlying != null)
            {
                return ConvertValue(value, underlying);
            }

            if (targetType == typeof(string))
            {
                return value;
            }

            if (targetType.IsGenericType && targetType.GetGenericTypeDefinition() == typeof(ParameterizedValue<>))
            {
                var valueType = targetType.GetGenericArguments()[0];
                return Activator.CreateInstance(targetType, ConvertValue(value, valueType));
            }

            try
            {
                if (targetType.IsEnum)
                {
                    return Enum.Parse(targetType, value.Trim(), true);
                }

                var trimmed = value.Trim();
                if (trimmed.StartsWith("0x", StringComparison.OrdinalIgnoreCase) && IsInteger(targetType))
                {
                    var n = ulong.Parse(trimmed[2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
                    return Convert.ChangeType(n, targetType, CultureInfo.InvariantCulture);
                }

                return Convert.ChangeType(trimmed, targetType, CultureInfo.InvariantCulture);
            }
            catch (Exception ex) when (ex is FormatException or OverflowException or InvalidCastException or ArgumentException)
            {
                throw new EncodingException(string.Format("The value `{0}` cannot be converted for property `{1}` ({2}).", value, Properties.PropertyName, targetType.Name), ex);
            }
        }

        private static bool IsInteger(Type type)
        {
            return type == typeof(byte) || type == typeof(sbyte) || type == typeof(short) || type == typeof(ushort)
                || type == typeof(int) || type == typeof(uint) || type == typeof(long) || type == typeof(ulong);
        }
    }
}
