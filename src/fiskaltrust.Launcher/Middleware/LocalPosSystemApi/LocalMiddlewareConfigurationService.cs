using System.Security.Cryptography;
using System.Text;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using Microsoft.Extensions.Options;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// Authenticates requests against the one cashbox this launcher runs, and serves its configuration.
    /// </summary>
    public class LocalMiddlewareConfigurationService : IMiddlewareConfigurationService
    {
        private readonly PosSystemApiCoreLocalOptions _options;

        public LocalMiddlewareConfigurationService(IOptions<PosSystemApiCoreLocalOptions> options)
        {
            _options = options.Value;
        }

        public Task<string?> GetConfiguration(Guid cashboxId, string accessToken, bool download = false)
        {
            if (cashboxId == _options.CashBoxId && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(accessToken), Encoding.UTF8.GetBytes(_options.AccessToken)))
            {
                return Task.FromResult<string?>(_options.Configuration);
            }

            return Task.FromResult<string?>(null);
        }
    }
}
