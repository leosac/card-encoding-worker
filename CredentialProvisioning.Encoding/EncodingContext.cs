using Leosac.CredentialProvisioning.Core.Contexts;
using Leosac.CredentialProvisioning.Core.Models;
using Leosac.CredentialProvisioning.Encoding.Key;

namespace Leosac.CredentialProvisioning.Encoding
{
    /// <summary>
    /// The encoding context.
    /// </summary>
    public class EncodingContext : CredentialContext<EncodingFragmentTemplateContent>
    {
        /// <summary>
        /// Previously loaded keys that can be referenced by templates.
        /// </summary>
        public KeyProvider? Keys { get; set; }

        /// <summary>Gets or sets the template parameters used to resolve action values.</summary>
        public CredentialFragmentTemplateParameter[]? Parameters { get; set; }

        /// <summary>Resolves a literal or template parameter using this context.</summary>
        /// <typeparam name="T">The numeric or convertible value type.</typeparam>
        /// <param name="value">The value to resolve.</param>
        /// <returns>The resolved value.</returns>
        public T Resolve<T>(ParameterizedValue<T> value) where T : struct, IConvertible
        {
            var parameters = Parameters?.ToDictionary(p => p.Name, p => (object?)p.Value, StringComparer.Ordinal)
                ?? new Dictionary<string, object?>();
            return value.Resolve(parameters);
        }
    }
}
