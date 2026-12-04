using fiskaltrust.ifPOS.v1.at;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.Middleware.Interface.Client;
using fiskaltrust.Middleware.Interface.Client.Soap;

namespace fiskaltrust.Launcher.Middleware.Signing
{
    /// <summary>IATSSCD client of the AT signing service, which speaks SOAP over https authenticated with the cashbox id and access token.</summary>
#pragma warning disable CS0618 // IATSSCD has to be implemented completely, including its obsolete sync members.
    public class SigningATSSCD : IATSSCD
    {
        private readonly IATSSCD _client;

        /// <summary>Whether the SCU with this url is hosted by the AT signing service, i.e. this client has to be used for it.</summary>
        public static bool ShouldUse(string? url) => SigningScu.IsSigningUrl(url, "AT");

        public SigningATSSCD(Guid cashBoxId, string accessToken, ClientConfiguration configuration)
        {
            var retryPolicyOptions = new RetryPolicyOptions
            {
                DelayBetweenRetries = configuration.DelayBetweenRetries != default ? configuration.DelayBetweenRetries : RetryPolicyOptions.Default.DelayBetweenRetries,
                Retries = configuration.RetryCount ?? RetryPolicyOptions.Default.Retries,
                ClientTimeout = configuration.Timeout != default ? configuration.Timeout : RetryPolicyOptions.Default.ClientTimeout
            };

            _client = SoapATSSCDFactory.CreateSSCDAsync(new SoapClientOptions
            {
                Url = new Uri(configuration.Url),
                RetryPolicyOptions = retryPolicyOptions,
                CashboxId = cashBoxId,
                AccessToken = accessToken
            }).Result;
        }

        public Task<CertificateResponse> CertificateAsync() => _client.CertificateAsync();
        public byte[] Certificate() => _client.Certificate();
        public IAsyncResult BeginCertificate(AsyncCallback callback, object state) => _client.BeginCertificate(callback, state);
        public byte[] EndCertificate(IAsyncResult result) => _client.EndCertificate(result);

        public Task<EchoResponse> EchoAsync(EchoRequest echoRequest) => _client.EchoAsync(echoRequest);
        public string Echo(string message) => _client.Echo(message);
        public IAsyncResult BeginEcho(string message, AsyncCallback callback, object state) => _client.BeginEcho(message, callback, state);
        public string EndEcho(IAsyncResult result) => _client.EndEcho(result);

        public Task<SignResponse> SignAsync(SignRequest signRequest) => _client.SignAsync(signRequest);
        public byte[] Sign(byte[] data) => _client.Sign(data);
        public IAsyncResult BeginSign(byte[] data, AsyncCallback callback, object state) => _client.BeginSign(data, callback, state);
        public byte[] EndSign(IAsyncResult result) => _client.EndSign(result);

        public Task<ZdaResponse> ZdaAsync() => _client.ZdaAsync();
        public string ZDA() => _client.ZDA();
        public IAsyncResult BeginZDA(AsyncCallback callback, object state) => _client.BeginZDA(callback, state);
        public string EndZDA(IAsyncResult result) => _client.EndZDA(result);
    }
}
