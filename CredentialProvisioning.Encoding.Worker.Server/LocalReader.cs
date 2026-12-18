using Leosac.CredentialProvisioning.Core.Models;
using Leosac.CredentialProvisioning.Encoding.Worker.Contracts;
using Leosac.CredentialProvisioning.Worker;
using LibLogicalAccess.Reader;
using Microsoft.Extensions.Options;

namespace Leosac.CredentialProvisioning.Encoding.Worker.Server
{
    public class LocalReader : IProductionNotification
    {
        protected readonly IOptions<Options> _options;
        protected readonly ILogger<LocalReader> _logger;

        public LocalReader(IOptions<Options> options, ILogger<LocalReader> logger)
        {
            _options = options;
            _logger = logger;
        }

        public Task NotifyError(string processId, string? message)
        {
            _logger.LogError("Error on Encoding Process `{ProcessId}`: {Message}", processId, message);
            return Task.CompletedTask;
        }

        public Task NotifyProcessCompleted(string processId, ProvisioningState state)
        {
            _logger.LogInformation("Encoding Process `{ProcessId}` completed with state: {State}", processId, state);
            return Task.CompletedTask;
        }

        public DeviceTarget Initialize(CredentialProcess<EncodingFragmentTemplateContent>? process)
        {
            var t = new DeviceTarget();
            var rp = PCSCReaderProvider.createInstance();
            var connectedReaders = rp.getReaderList();
            var contactlessReader = _options.Value.ContactlessReader;
            var contactlessUnit = (string.IsNullOrEmpty(contactlessReader) ? rp.createReaderUnit() : connectedReaders.FirstOrDefault(r => r.getName() == contactlessReader)) as PCSCReaderUnit;
            if (contactlessUnit == null)
            {
                _logger.LogError("The expected contactless PC/SC reader `{Reader}` wasn't found.", contactlessReader);
            }
            else
            {
                t.ContactlessDevice = new Encoding.LLA.LLADeviceContext
                {
                    ReaderUnit = contactlessUnit
                };
            }

            var samReader = _options.Value.SAMReader;
            if (!string.IsNullOrEmpty(samReader))
            {
                var samUnit = connectedReaders.FirstOrDefault(r => r.getName() == samReader) as PCSCReaderUnit;
                if (samUnit == null)
                {
                    _logger.LogWarning("The expected SAM PC/SC reader `{Reader}` wasn't found, continuing without SAM.", samReader);
                }
                else
                {
                    t.SAMDevice = new Encoding.LLA.LLADeviceContext
                    {
                        ReaderUnit = samUnit
                    };
                }
            }
            t.Notification = this;
            return t;
        }
    }
}
