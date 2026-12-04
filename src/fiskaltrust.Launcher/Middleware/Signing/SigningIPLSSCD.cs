using System.Net.Http.Json;
using System.Text.Json;
using fiskaltrust.ifPOS.v2;
using fiskaltrust.ifPOS.v2.pl;
using fiskaltrust.Middleware.Abstractions;

namespace fiskaltrust.Launcher.Middleware.Signing
{
    /// <summary>IPLSSCD client of the PL signing service (v2 binding, served below /sandbox like in the CloudCashbox and the Android launcher).</summary>
    public class SigningIPLSSCD : IPLSSCD
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly HttpClient _httpClient;

        /// <summary>Whether the SCU with this url is hosted by the PL signing service, i.e. this client has to be used for it.</summary>
        public static bool ShouldUse(string? url) => SigningScu.IsSigningUrl(url, "PL");

        public SigningIPLSSCD(Guid cashBoxId, string accessToken, ClientConfiguration clientConfiguration)
        {
            var url = clientConfiguration.Url.EndsWith('/') ? clientConfiguration.Url : clientConfiguration.Url + "/";

            _httpClient = new HttpClient { BaseAddress = new Uri(url) };
            _httpClient.DefaultRequestHeaders.Add("x-cashbox-id", cashBoxId.ToString());
            _httpClient.DefaultRequestHeaders.Add("x-cashbox-accesstoken", accessToken);
        }

        public async Task<EchoResponse> EchoAsync(EchoRequest request)
        {
            var response = await _httpClient.PostAsJsonAsync("/sandbox/v2/Echo", request);
            return await ReadAsync<EchoResponse>(response, "echo");
        }

        public async Task<PLSSCDInfo> GetInfoAsync()
        {
            var response = await _httpClient.GetAsync("/sandbox/v2/GetInfo");
            return await ReadAsync<PLSSCDInfo>(response, "get PLSSCD info");
        }

        public async Task<ProcessResponse> ProcessReceiptAsync(ProcessRequest request)
        {
            var response = await _httpClient.PostAsJsonAsync("/sandbox/v2/ProcessReceipt", request);
            return await ReadAsync<ProcessResponse>(response, "process receipt");
        }

        private static async Task<T> ReadAsync<T>(HttpResponseMessage response, string action)
        {
            var content = await response.Content.ReadAsStringAsync();
            if (!response.IsSuccessStatusCode)
            {
                throw new Exception($"Failed to {action} with result {content}. Status code: {response.StatusCode}");
            }

            return JsonSerializer.Deserialize<T>(content, JsonOptions) ?? throw new Exception($"Failed to {action}: the signing service returned an empty response.");
        }
    }
}
