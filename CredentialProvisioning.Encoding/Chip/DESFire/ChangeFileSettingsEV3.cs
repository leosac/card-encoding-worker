namespace Leosac.CredentialProvisioning.Encoding.Chip.DESFire
{
    /// <summary>
    /// Change a file settings EV3.
    /// </summary>
    public class ChangeFileSettingsEV3 : ChangeFileSettingsEV2
    {
        /// <summary>
        /// See <see cref="EncodingActionProperties.Name" />.
        /// </summary>
        public override string Name => "Change File Settings EV3";

        /// <summary>
        /// Enable SDM/Mirroring.
        /// </summary>
        public bool SdmAndMirroring { get; set; }

        /// <summary>
        /// Optional TMC Limit, if the file is a Transaction MAC file.
        /// </summary>
        public uint TmcLimit { get; set; }

        /// <summary>Enables mirroring of the card UID in the SDM file.</summary>
        public bool SdmVcuid { get; set; }

        /// <summary>Enables mirroring of the SDM read counter.</summary>
        public bool SdmReadCtr { get; set; }

        /// <summary>Enables enforcement of the SDM read-counter limit.</summary>
        public bool SdmReadCtrLimit { get; set; }

        /// <summary>Enables encryption of the configured SDM file data.</summary>
        public bool SdmEncFileData { get; set; }

        /// <summary>Enables ASCII encoding for mirrored SDM data.</summary>
        public bool SdmAsciiEncoding { get; set; }

        /// <summary>Access rights used by the SDM file.</summary>
        public DESFireAccessRights SdmAccessRights { get; set; }

        /// <summary>Byte offset of the mirrored card UID.</summary>
        public uint SdmVcuidOffset { get; set; }

        /// <summary>Byte offset of the mirrored read counter.</summary>
        public uint SdmReadCtrOffset { get; set; }

        /// <summary>Byte offset of the PICC data.</summary>
        public uint SdmPiccDataOffset { get; set; }

        /// <summary>Byte offset where the SDM MAC input begins.</summary>
        public uint SdmMacInputOffset { get; set; }

        /// <summary>Byte offset of the encrypted SDM data.</summary>
        public uint SdmEncOffset { get; set; }

        /// <summary>Length in bytes of the encrypted SDM data.</summary>
        public uint SdmEncLength { get; set; }

        /// <summary>Maximum permitted SDM read-counter value.</summary>
        public uint SdmReadCtrLimitValue { get; set; }

        /// <summary>Byte offset of the SDM MAC.</summary>
        public uint SdmMacOffset { get; set; }
    }
}
