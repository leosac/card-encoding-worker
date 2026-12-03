namespace Leosac.CredentialProvisioning.Encoding.Services
{
    /// <summary>
    /// Prepare Biometric data encoding service, for further writing.
    /// </summary>
    public class PrepareBiometricDataService : EncodingServiceProperties
    {
        /// <summary>
        /// Biometric product.
        /// </summary>
        public enum BiometricProduct
        {
            /// <summary>
            /// Morpho Access reader.
            /// </summary>
            MorphoAccess,
            /// <summary>
            /// Morpho Access SIGMA reader.
            /// </summary>
            MorphoAccessSIGMA,
            /// <summary>
            /// STid biometric reader.
            /// </summary>
            STid
        }

        /// <summary>Supported fingerprint template formats.</summary>
        public enum TemplateFormat
        {
            /// <summary>Morpho CFV format.</summary>
            Morpho_CFV = 0,
            /// <summary>Obsolete alias for <see cref="Morpho_CFV"/>.</summary>
            [Obsolete("TemplateFormat.Sagem_CFV is obsolete. Use TemplateFormat.Morpho_CFV instead.")]
            Sagem_CFV = 0,
            /// <summary>Morpho PKMAT format.</summary>
            Morpho_PkMat = 1,
            /// <summary>Obsolete alias for <see cref="Morpho_PkMat"/>.</summary>
            [Obsolete("TemplateFormat.Sagem_PKMAT is obsolete. Use TemplateFormat.Morpho_PkMat instead.")]
            Sagem_PKMAT = 1,
            /// <summary>Morpho PKCOMP V2 format.</summary>
            Morpho_PkCompV2 = 2,
            /// <summary>Obsolete alias for <see cref="Morpho_PkCompV2"/>.</summary>
            [Obsolete("TemplateFormat.Sagem_PKCOMPV2 is obsolete. Use TemplateFormat.Morpho_PkCompV2 instead.")]
            Sagem_PKCOMPV2 = 2,
            /// <summary>Morpho PKLite format.</summary>
            Morpho_PkLite = 3,
            /// <summary>ANSI INCITS 378 format.</summary>
            ANSI_378 = 10,
            /// <summary>ANSI INCITS 378-2009 format.</summary>
            ANSI_378_2009 = 11,
            /// <summary>ISO/IEC 19794-2 format.</summary>
            ISO_19794_2 = 20,
            /// <summary>ISO/IEC 19794-2:2011 format.</summary>
            ISO_19794_2_2011 = 23,
            /// <summary>ISO/IEC 19794-2 compact format without security features.</summary>
            ISO_19794_2_CF_NS = 21,
            /// <summary>ISO/IEC 19794-2 compact format with security features.</summary>
            ISO_19794_2_CF_CS = 22
        }

        /// <summary>
        /// Default constructor.
        /// </summary>
        public PrepareBiometricDataService()
        {
            BufferBehavior = EncodingServiceBufferBehavior.Overwrite;
            Product = BiometricProduct.MorphoAccess;
            Format = TemplateFormat.Morpho_CFV;
        }

        /// <summary>
        /// The targeted biometric product.
        /// </summary>
        public BiometricProduct Product { get; set; }

        /// <summary>
        /// The template format.
        /// </summary>
        public TemplateFormat Format { get; set; }

        /// <summary>
        /// The finger templates fields.
        /// </summary>
        public string[] Templates { get; set; } = ["BioData_0"];

        /// <summary>
        /// The CardId field (Morpho only).
        /// </summary>
        public string? CardIdField { get; set; } = "Uid";

        /// <summary>
        /// The Username field (Morpho only).
        /// </summary>
        public string? UsernameField { get; set; } = "Username";

        /// <summary>
        /// The duress finger field (Morpho only).
        /// </summary>
        public string? DuressFingerField { get; set; }

        /// <summary>
        /// Fingerprint exemption field (STid only).
        /// </summary>
        public string? FingerExemptionField { get; set; }
    }
}
