using System.Net;
using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;

namespace fiskaltrust.Launcher.Middleware.Helipad
{
    public class HelipadException : Exception
    {
        public HttpStatusCode StatusCode { get; }

        public HelipadException(string message, HttpStatusCode statusCode) : base(message)
        {
            StatusCode = statusCode;
        }
    }

    /// <summary>The calls of the <see cref="HelipadUploader"/> to Helipad, for the one queue of the cashbox.</summary>
    public interface IHelipadService
    {
        /// <summary>The position up to which the entity (e.g. "queueitem") was uploaded already.</summary>
        Task<long> GetPointerAsync(string entity, CancellationToken cancellationToken = default);

        /// <summary>Uploads a chunk of the journal of an entity.</summary>
        Task UploadDataAsync(Stream data, string entity, CancellationToken cancellationToken = default);

        /// <summary>Uploads one item (a json object) of the configuration of the cashbox, e.g. to "queue" or "signaturcreationunitde".</summary>
        Task UploadConfigurationItemAsync(string path, string json, CancellationToken cancellationToken = default);
    }

    public class HelipadService : IHelipadService
    {
        private readonly HttpClient _httpClient;
        private readonly Uri _baseAddress;
        private readonly Guid _cashBoxId;
        private readonly string _accessToken;
        private readonly Guid _queueId;

        public HelipadService(HttpClient httpClient, Uri baseAddress, Guid cashBoxId, string accessToken, Guid queueId)
        {
            _httpClient = httpClient;
            _baseAddress = baseAddress.ToString().EndsWith('/') ? baseAddress : new Uri(baseAddress + "/");
            _cashBoxId = cashBoxId;
            _accessToken = accessToken;
            _queueId = queueId;
        }

        public async Task<long> GetPointerAsync(string entity, CancellationToken cancellationToken = default)
        {
            using var request = CreateRequest(HttpMethod.Get, $"api/service/{entity}/pointer/{_queueId}", withVersion: true);
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            var content = await response.Content.ReadAsStringAsync(cancellationToken);
            if (!response.IsSuccessStatusCode)
            {
                throw new HelipadException(content, response.StatusCode);
            }

            return JsonSerializer.Deserialize<long>(content);
        }

        public async Task UploadDataAsync(Stream data, string entity, CancellationToken cancellationToken = default)
        {
            using var request = CreateRequest(HttpMethod.Put, $"api/service/{entity}/{_queueId}", withVersion: true);
            request.Content = new StreamContent(data);
            request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/json");

            await SendAndEnsureAcceptedAsync(request, cancellationToken);
        }

        public async Task UploadConfigurationItemAsync(string path, string json, CancellationToken cancellationToken = default)
        {
            using var request = CreateRequest(HttpMethod.Put, $"api/service/{path}", withVersion: false);
            request.Content = new StringContent(json, Encoding.UTF8, "application/json");

            await SendAndEnsureAcceptedAsync(request, cancellationToken);
        }

        private HttpRequestMessage CreateRequest(HttpMethod method, string relativeUrl, bool withVersion)
        {
            var request = new HttpRequestMessage(method, new Uri(_baseAddress, relativeUrl));
            request.Headers.Add("cashboxid", _cashBoxId.ToString());
            request.Headers.Add("accesstoken", _accessToken);
            if (withVersion)
            {
                request.Headers.Add("version", "v0");
            }

            return request;
        }

        private async Task SendAndEnsureAcceptedAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            using var response = await _httpClient.SendAsync(request, cancellationToken);
            if (response.StatusCode is not (HttpStatusCode.NoContent or HttpStatusCode.Accepted or HttpStatusCode.Created or HttpStatusCode.OK))
            {
                throw new HelipadException(await response.Content.ReadAsStringAsync(cancellationToken), response.StatusCode);
            }
        }
    }
}
