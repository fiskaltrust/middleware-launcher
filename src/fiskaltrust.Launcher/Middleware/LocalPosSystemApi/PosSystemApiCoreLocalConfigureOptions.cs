using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.storage.serialization.V0;
using Microsoft.Extensions.Options;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// Resolves <see cref="PosSystemApiCoreLocalOptions"/> from <see cref="LocalPosSystemApiHelperConfiguration"/>:
    /// the URLs and the database path are derived from the cashbox configuration and the sandbox setting, and overrides set in the
    /// helper configuration take precedence. Missing required values are reported by data annotation validation.
    /// </summary>
    public class PosSystemApiCoreLocalConfigureOptions : IConfigureOptions<PosSystemApiCoreLocalOptions>
    {
        public const string PosSystemApiCloudUriSandbox = "https://possystem-api-sandbox.fiskaltrust.eu";
        public const string PosSystemApiCloudUriProduction = "https://possystem-api.fiskaltrust.eu";
        public const string MessageBusUriSandbox = "gateway-sandbox.fiskaltrust.eu/mqtt";
        public const string MessageBusUriProduction = "gateway.fiskaltrust.eu/mqtt";

        private readonly LocalPosSystemApiHelperConfiguration _helperConfiguration;

        public PosSystemApiCoreLocalConfigureOptions(IOptions<LocalPosSystemApiHelperConfiguration> helperConfiguration)
        {
            _helperConfiguration = helperConfiguration.Value;
        }

        /// <exception cref="InvalidOperationException">The cashbox does not contain exactly one queue and the helper.</exception>
        public void Configure(PosSystemApiCoreLocalOptions options)
        {
            var input = _helperConfiguration;

            options.CashBoxId = input.CashBoxId;
            options.AccessToken = input.AccessToken!;
            options.Configuration = input.Configuration!;
            options.Sandbox = input.Sandbox;
            options.MessageBusUri = input.MessageBusUri
                ?? (input.Sandbox is true ? MessageBusUriSandbox : MessageBusUriProduction);
            options.PosSystemApiCloudUri = input.PosSystemApiCloudUri
                ?? new Uri(input.Sandbox is true ? PosSystemApiCloudUriSandbox : PosSystemApiCloudUriProduction);

            if (input.Configuration is null)
            {
                return;
            }

            var cashBoxConfiguration = CashBoxConfigurationExt.Deserialize(input.Configuration);
            var queue = cashBoxConfiguration.ftQueues?.Length == 1
                ? cashBoxConfiguration.ftQueues[0]
                : throw new InvalidOperationException("Exactly one queue must be configured for each cashbox.");

            options.LocalPosSystemApiHelperUrl = input.LocalPosSystemApiHelperUrl ?? GetHelperUrl(cashBoxConfiguration);
            options.DatabasePath = input.DatabasePath
                ?? Path.Combine(input.ServiceFolder ?? throw new InvalidOperationException("Missing configuration value 'servicefolder'."), $"possystemapi-{options.CashBoxId}-{queue.Id}.sqlite");
        }

        private string GetHelperUrl(ftCashBoxConfiguration cashBoxConfiguration)
        {
            var helperId = _helperConfiguration.HelperId ?? throw new InvalidOperationException("The id of the helper is required to find its url.");
            var helper = cashBoxConfiguration.helpers?.FirstOrDefault(h => h.Id == helperId)
                ?? throw new InvalidOperationException($"The {MiddlewareProvider.LocalPosSystemApiHelper} helper ({helperId}) is not part of the cashbox configuration.");
            var url = helper.Url?.FirstOrDefault() ?? throw new InvalidOperationException($"The {MiddlewareProvider.LocalPosSystemApiHelper} helper ({helper.Id}) has no url configured.");
            return url.Replace("rest://", "http://");
        }
    }
}
