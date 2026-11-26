using fiskaltrust.ifPOS.v2;
using fiskaltrust.ifPOS.v2.es;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.Middleware.Interface.Client;
using fiskaltrust.Middleware.Interface.Client.Http;

namespace fiskaltrust.Launcher.Middleware.Signing
{
    /// <summary>IESSSCD client of the ES signing service, authenticated with the cashbox id and access token.</summary>
    public class SigningESSSCD : IESSSCD
    {
        private readonly IESSSCD _client;

        /// <summary>Whether the SCU with this url is hosted by the ES signing service, i.e. this client has to be used for it.</summary>
        public static bool ShouldUse(string? url) => SigningScu.IsSigningUrl(url, "ES");

        public SigningESSSCD(Guid cashBoxId, string accessToken, ClientConfiguration configuration)
        {
            var retryPolicyOptions = new RetryPolicyOptions
            {
                DelayBetweenRetries = configuration.DelayBetweenRetries != default ? configuration.DelayBetweenRetries : RetryPolicyOptions.Default.DelayBetweenRetries,
                Retries = configuration.RetryCount ?? RetryPolicyOptions.Default.Retries,
                ClientTimeout = configuration.Timeout != default ? configuration.Timeout : RetryPolicyOptions.Default.ClientTimeout
            };

            _client = HttpESSSCDFactory.CreateSSCDAsync(new HttpESSSCDClientOptions
            {
                Url = new Uri(configuration.Url),
                RetryPolicyOptions = retryPolicyOptions,
                DisableSslValidation = false,
                CashboxId = cashBoxId,
                AccessToken = accessToken
            }).Result;
        }

        public Task<EchoResponse> EchoAsync(EchoRequest request) => _client.EchoAsync(request);

        public Task<ESSSCDInfo> GetInfoAsync() => _client.GetInfoAsync();

        public Task<ProcessResponse> ProcessReceiptAsync(ProcessRequest request) => _client.ProcessReceiptAsync(request);
    }
}
