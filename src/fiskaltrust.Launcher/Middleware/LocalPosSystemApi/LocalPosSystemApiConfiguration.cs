using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.storage.serialization.V0;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// The settings of the local PosSystem API, resolved from the launcher configuration and the cashbox configuration.
    /// The helper of the same name derives them from its own configuration in the same way; the values of its
    /// configuration entry in the cashbox (if there is one) take precedence over the derived ones.
    /// </summary>
    public class LocalPosSystemApiConfiguration
    {
        public const string PosSystemApiCloudUriSandbox = "https://possystem-api-sandbox.fiskaltrust.eu";
        public const string PosSystemApiCloudUriProduction = "https://possystem-api.fiskaltrust.eu";
        public const string MessageBusUriSandbox = "gateway-sandbox.fiskaltrust.eu/mqtt";
        public const string MessageBusUriProduction = "gateway.fiskaltrust.eu/mqtt";

        public Guid CashBoxId { get; init; }
        public string AccessToken { get; init; } = null!;

        /// <summary>The serialized configuration of the cashbox.</summary>
        public string Configuration { get; init; } = null!;

        public bool Sandbox { get; init; }

        /// <summary>The address the local PosSystem API listens on.</summary>
        public Uri LocalPosSystemApiHelperUrl { get; init; } = null!;

        public Uri PosSystemApiCloudUri { get; init; } = null!;
        public string MessageBusUri { get; init; } = null!;
        public string DatabasePath { get; init; } = null!;

        /// <exception cref="InvalidOperationException">The cashbox does not contain exactly one queue and one LocalPosSystemApi helper.</exception>
        public static LocalPosSystemApiConfiguration FromConfiguration(LauncherConfiguration launcherConfiguration, ftCashBoxConfiguration cashBoxConfiguration)
        {
            var cashBoxId = launcherConfiguration.CashboxId ?? throw new InvalidOperationException("The cashbox id is required to run the PosSystem API.");
            var accessToken = launcherConfiguration.AccessToken ?? throw new InvalidOperationException("The access token is required to run the PosSystem API.");
            var sandbox = launcherConfiguration.Sandbox!.Value;

            var queue = cashBoxConfiguration.ftQueues?.Length == 1
                ? cashBoxConfiguration.ftQueues[0]
                : throw new InvalidOperationException("Exactly one queue must be configured for each cashbox.");

            var helper = GetHelper(cashBoxConfiguration);
            string? GetOverride(string key) => helper.Configuration
                .FirstOrDefault(entry => entry.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value?.ToString() is { Length: > 0 } value ? value : null;

            return new LocalPosSystemApiConfiguration
            {
                CashBoxId = cashBoxId,
                AccessToken = accessToken,
                Configuration = cashBoxConfiguration.Serialize(),
                Sandbox = sandbox,
                LocalPosSystemApiHelperUrl = new Uri(GetOverride("LocalPosSystemApiHelperUrl") ?? GetHelperUrl(helper)),
                PosSystemApiCloudUri = new Uri(GetOverride("PosSystemApiCloudUri") ?? (sandbox ? PosSystemApiCloudUriSandbox : PosSystemApiCloudUriProduction)),
                MessageBusUri = GetOverride("MessageBusUri") ?? (sandbox ? MessageBusUriSandbox : MessageBusUriProduction),
                DatabasePath = GetOverride("DatabasePath") ?? Path.Combine(launcherConfiguration.ServiceFolder!, "service", $"possystemapi-{cashBoxId}-{queue.Id}.sqlite"),
            };
        }

        private static PackageConfiguration GetHelper(ftCashBoxConfiguration cashBoxConfiguration)
        {
            var helpers = cashBoxConfiguration.helpers?.Where(h => h.Package == MiddlewarePackages.LocalPosSystemApiHelper).ToList() ?? [];
            return helpers.Count switch
            {
                1 => helpers[0],
                0 => throw new InvalidOperationException($"The cashbox contains no {MiddlewarePackages.LocalPosSystemApiHelper} helper, which defines where the PosSystem API is served. Add it to the cashbox."),
                _ => throw new InvalidOperationException($"Multiple {MiddlewarePackages.LocalPosSystemApiHelper} helpers found in the cashbox. Only one helper per cashbox is allowed."),
            };
        }

        private static string GetHelperUrl(PackageConfiguration helper)
        {
            var url = helper.Url?.FirstOrDefault() ?? throw new InvalidOperationException($"The {MiddlewarePackages.LocalPosSystemApiHelper} helper ({helper.Id}) has no url configured.");
            return url.Replace("rest://", "http://");
        }
    }
}
