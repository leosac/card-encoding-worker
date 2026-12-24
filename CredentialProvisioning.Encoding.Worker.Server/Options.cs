using Leosac.ServerHelper;

namespace Leosac.CredentialProvisioning.Encoding.Worker.Server
{
    public class Options
    {
        public string? TemplateRepository { get; set; }

        public string? KeyStore { get; set; }

        public bool? ManagementApi { get; set; }

        public string? APIKey { get; set; }

        public string? APIKeyFile { get; set; }

        public string? DataIntegrityKey { get; set; }

        public string? DataIntegrityKeyFile { get; set; }

        public bool? EnableSwagger { get; set; }

        public ReaderType ReaderType { get; set; } = ReaderType.Remote;

        public string ContactlessReader { get; set; } = string.Empty;

        public string SAMReader { get; set; } = "SAM";

        public string? PKCS11Library { get; set; }

        public string? PKCS11Password { get; set; }

        /// <summary>Label of the HSM token to use (resolved to its slot at start); empty: <see cref="PKCS11Slot"/>, else the first token.</summary>
        public string? PKCS11TokenLabel { get; set; }

        /// <summary>Slot of the HSM token to use, when no label is given.</summary>
        public ulong? PKCS11Slot { get; set; }

        public JwtSettings JWT { get; set; } = new();

        public JwtSettings? CompletionJWT { get; set; }

        /// <summary>Templates and keys from the team's bundle (Credential Provisioning Server, team page, Workers tab); off when neither server nor file is set.</summary>
        public ProvisioningOptions Provisioning { get; set; } = new();
    }

    public class ProvisioningOptions : Leosac.CredentialProvisioning.Worker.Provisioning.WorkerProvisioningOptions
    {
        public ProvisioningOptions()
        {
            FragmentType = "RFID";
        }

        /// <summary>File holding the provisioning token (e.g. a Docker secret), instead of <c>Token</c>.</summary>
        public string? TokenFile { get; set; }
    }
}
