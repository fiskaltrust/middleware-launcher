using System.Net.Http.Json;
using fiskaltrust.ifPOS.v1.it;
using fiskaltrust.Middleware.Abstractions;

namespace fiskaltrust.Launcher.Middleware.Signing
{
    /// <summary>IITSSCD client of the IT signing service. Only the commands the queue needs are supported.</summary>
    public class SigningITITSSCD : IITSSCD
    {
        // The signing service waits up to 120s for the RT printer and only then runs its "did the printer
        // already print this?" recovery. Giving up before that discards the recovered document and reports
        // a failure for a document that exists on paper — one sale, two fiscal documents.
        private static readonly TimeSpan DefaultCommandTimeout = TimeSpan.FromSeconds(180);

        // The per-cashbox sign lock of the signing service is leased for 5 minutes. A call that outlives the lease
        // would let a second sign start against the same printer, which is a duplicate of its own.
        private static readonly TimeSpan MaxCommandTimeout = TimeSpan.FromSeconds(240);

        private readonly HttpClient _httpClient;

        /// <summary>Whether the SCU with this url is hosted by the IT signing service, i.e. this client has to be used for it.</summary>
        public static bool ShouldUse(string? url) => SigningScu.IsSigningUrl(url, "IT");

        public SigningITITSSCD(Guid cashBoxId, string accessToken, ClientConfiguration clientConfiguration)
        {
            var url = clientConfiguration.Url.EndsWith('/') ? clientConfiguration.Url : clientConfiguration.Url + "/";

            _httpClient = new HttpClient
            {
                BaseAddress = new Uri(url),
                Timeout = ResolveCommandTimeout(clientConfiguration.Timeout)
            };
            _httpClient.DefaultRequestHeaders.Add("cashboxid", cashBoxId.ToString());
            _httpClient.DefaultRequestHeaders.Add("accesstoken", accessToken);
        }

        /// <summary>The time the client waits for the signing service, i.e. the timeout of the underlying HTTP client.</summary>
        public TimeSpan CommandTimeout => _httpClient.Timeout;

        /// <summary>
        /// The timeout normally arrives as <see cref="TimeSpan.Zero"/> (it is only filled when scu-timeout-ms is configured),
        /// which HttpClient.Timeout rejects. RetryCount is deliberately not honoured: re-sending ProcessReceipt is a second
        /// fiscal command to a printer that may already have printed.
        /// </summary>
        private static TimeSpan ResolveCommandTimeout(TimeSpan configured)
        {
            if (configured <= TimeSpan.Zero)
            {
                return DefaultCommandTimeout;
            }

            return configured < MaxCommandTimeout ? configured : MaxCommandTimeout;
        }

        public async Task<ScuItEchoResponse> EchoAsync(ScuItEchoRequest request)
        {
            var response = await _httpClient.PostAsJsonAsync("itsscd/v1/Echo", request);
            return (await response.Content.ReadFromJsonAsync<ScuItEchoResponse>())!;
        }

        public async Task<RTInfo> GetRTInfoAsync()
        {
            var response = await _httpClient.GetAsync("itsscd/v1/GetRTInfo");
            return (await response.Content.ReadFromJsonAsync<RTInfo>())!;
        }

        public async Task<ProcessResponse> ProcessReceiptAsync(ProcessRequest request)
        {
            var response = await _httpClient.PostAsJsonAsync("itsscd/v1/ProcessReceipt", request);
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception("Failed to process receipt with result " + await response.Content.ReadAsStringAsync() + ". Status code: " + response.StatusCode);
            }

            return (await response.Content.ReadFromJsonAsync<ProcessResponse>())!;
        }

        public Task<DailyClosingResponse> ExecuteDailyClosingAsync(DailyClosingRequest request) => throw new NotImplementedException();

        public Task<FiscalReceiptResponse> FiscalReceiptInvoiceAsync(FiscalReceiptInvoice request) => throw new NotImplementedException();

        public Task<FiscalReceiptResponse> FiscalReceiptRefundAsync(FiscalReceiptRefund request) => throw new NotImplementedException();

        public Task<DeviceInfo> GetDeviceInfoAsync() => throw new NotImplementedException();

        public Task<Response> NonFiscalReceiptAsync(NonFiscalRequest request) => throw new NotImplementedException();
    }
}
