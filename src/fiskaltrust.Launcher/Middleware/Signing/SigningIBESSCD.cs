using System.Net.Http.Json;
using System.Text.Json;
using fiskaltrust.ifPOS.v2;
using fiskaltrust.ifPOS.v2.be;
using fiskaltrust.Middleware.Abstractions;

namespace fiskaltrust.Launcher.Middleware.Signing
{
    /// <summary>IBESSCD client of the BE signing service (v2 binding, served below /zwartedoos like in the CloudCashbox).</summary>
    public class SigningIBESSCD : IBESSCD
    {
        private static readonly JsonSerializerOptions JsonOptions = new() { PropertyNameCaseInsensitive = true };

        private readonly HttpClient _httpClient;

        /// <summary>Whether the SCU with this url is hosted by the BE signing service, i.e. this client has to be used for it.</summary>
        public static bool ShouldUse(string? url) => SigningScu.IsSigningUrl(url, "BE");

        public SigningIBESSCD(Guid cashBoxId, string accessToken, ClientConfiguration clientConfiguration)
        {
            var url = clientConfiguration.Url.EndsWith('/') ? clientConfiguration.Url : clientConfiguration.Url + "/";

            _httpClient = new HttpClient { BaseAddress = new Uri(url) };
            _httpClient.DefaultRequestHeaders.Add("x-cashbox-id", cashBoxId.ToString());
            _httpClient.DefaultRequestHeaders.Add("x-cashbox-accesstoken", accessToken);
        }

        public async Task<EchoResponse> EchoAsync(EchoRequest request)
        {
            var response = await _httpClient.PostAsJsonAsync("/zwartedoos/v2/Echo", request);
            return await ReadAsync<EchoResponse>(response, "echo");
        }

        public async Task<BESSCDInfo> GetInfoAsync()
        {
            var response = await _httpClient.GetAsync("/zwartedoos/v2/Info");
            return await ReadAsync<BESSCDInfo>(response, "get BESSCD info");
        }

        public async Task<ifPOS.v2.be.ProcessResponse> ProcessReceiptAsync(ProcessRequest request)
        {
            var response = await _httpClient.PostAsJsonAsync("/zwartedoos/v2/ProcessReceipt", request);
            return await ReadAsync<ifPOS.v2.be.ProcessResponse>(response, "process receipt");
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
