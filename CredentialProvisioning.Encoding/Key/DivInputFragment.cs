namespace Leosac.CredentialProvisioning.Encoding.Key
{
    /// <summary>
    /// Div Input fragment.
    /// </summary>
    public class DivInputFragment
    {
        /// <summary>
        /// The fragment type.
        /// </summary>
        public DivInputFragmentType Type { get; set; }

        /// <summary>
        /// The fragment value.
        /// </summary>
        public string Value { get; set; } = string.Empty;
    }
}
