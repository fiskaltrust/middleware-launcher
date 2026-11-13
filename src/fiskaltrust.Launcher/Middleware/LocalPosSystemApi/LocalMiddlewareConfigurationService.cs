using System.Security.Cryptography;
using System.Text;
using fiskaltrust.Api.PosSystem.Core.Interfaces;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// Authenticates requests against the one cashbox this launcher runs, and serves its configuration.
    /// </summary>
    public class LocalMiddlewareConfigurationService : IMiddlewareConfigurationService
    {
        private readonly LocalPosSystemApiConfiguration _configuration;

        public LocalMiddlewareConfigurationService(LocalPosSystemApiConfiguration configuration)
        {
            _configuration = configuration;
        }

        public Task<string?> GetConfiguration(Guid cashboxId, string accessToken, bool download = false)
        {
            if (cashboxId == _configuration.CashBoxId && CryptographicOperations.FixedTimeEquals(Encoding.UTF8.GetBytes(accessToken), Encoding.UTF8.GetBytes(_configuration.AccessToken)))
            {
                return Task.FromResult<string?>(_configuration.Configuration);
            }

            return Task.FromResult<string?>(null);
        }
    }
}
