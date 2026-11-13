using Microsoft.AspNetCore.Http;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// Forwards the requests the local PosSystem API does not serve itself (cart, issue and order) to the cloud PosSystem API.
    /// </summary>
    public class CloudClient
    {
        private static readonly HashSet<string> StandardHopByHopHeaders = new(StringComparer.OrdinalIgnoreCase)
        {
            "Connection",
            "Keep-Alive",
            "Proxy-Authenticate",
            "Proxy-Authorization",
            "TE",
            "Trailer",
            "Transfer-Encoding",
            "Upgrade",
        };

        private readonly HttpClient _httpClient;
        private readonly string _baseUrl;

        public CloudClient(HttpClient httpClient, string baseUrl)
        {
            _httpClient = httpClient;
            _baseUrl = baseUrl.TrimEnd('/');
        }

        public async Task<IResult> ForwardAsync(HttpContext context)
        {
            var targetUrl = $"{_baseUrl}{context.Request.Path}{context.Request.QueryString}";

            using var requestMessage = new HttpRequestMessage(new HttpMethod(context.Request.Method), targetUrl);

            if (context.Request.ContentLength > 0)
            {
                requestMessage.Content = new StreamContent(context.Request.Body);
            }

            foreach (var header in context.Request.Headers)
            {
                if (header.Key.Equals("Host", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                if (!requestMessage.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray()))
                {
                    requestMessage.Content?.Headers.TryAddWithoutValidation(header.Key, header.Value.ToArray());
                }
            }

            using var response = await _httpClient.SendAsync(requestMessage, HttpCompletionOption.ResponseHeadersRead);

            context.Response.StatusCode = (int)response.StatusCode;

            var connectionHopByHop = GetConnectionHopByHopHeaders(response.Headers.Connection);

            foreach (var header in response.Headers)
            {
                if (!IsHopByHopHeader(header.Key, connectionHopByHop))
                {
                    context.Response.Headers[header.Key] = header.Value.ToArray();
                }
            }

            foreach (var header in response.Content.Headers)
            {
                if (!IsHopByHopHeader(header.Key, connectionHopByHop))
                {
                    context.Response.Headers[header.Key] = header.Value.ToArray();
                }
            }

            await response.Content.CopyToAsync(context.Response.Body);

            return Results.Empty;
        }

        private static bool IsHopByHopHeader(string headerName, HashSet<string> connectionHopByHop)
            => StandardHopByHopHeaders.Contains(headerName) || connectionHopByHop.Contains(headerName);

        private static HashSet<string> GetConnectionHopByHopHeaders(IEnumerable<string> connectionValues)
        {
            var result = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (var value in connectionValues)
            {
                if (string.IsNullOrWhiteSpace(value) || value.Equals("close", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                foreach (var token in value.Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries))
                {
                    result.Add(token);
                }
            }

            return result;
        }
    }
}
