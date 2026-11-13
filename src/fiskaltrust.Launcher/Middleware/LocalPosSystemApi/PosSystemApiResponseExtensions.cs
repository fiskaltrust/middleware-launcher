using System.Text;
using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core.Models;
using Microsoft.AspNetCore.Http;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    public static class PosSystemApiResponseExtensions
    {
        public static IResult ToHttpResult(this PosSystemApiResponse response) => new PosSystemApiHttpResult(response);
    }

    internal class PosSystemApiHttpResult : IResult
    {
        private readonly PosSystemApiResponse _response;

        public PosSystemApiHttpResult(PosSystemApiResponse response)
        {
            _response = response;
        }

        public async Task ExecuteAsync(HttpContext context)
        {
            context.Response.StatusCode = _response.StatusCode;
            context.Response.ContentType = _response.ContentType;

            if (!string.IsNullOrEmpty(_response.Location))
            {
                context.Response.Headers.Location = _response.Location;
            }

            foreach (var header in _response.Headers)
            {
                context.Response.Headers[header.Key] = header.Value;
            }

            if (_response.Content is null)
            {
                return;
            }

            switch (_response.Content)
            {
                case ResponseBody.Text text:
                    context.Response.ContentLength = Encoding.UTF8.GetByteCount(text.Value ?? "");
                    await context.Response.WriteAsync(text.Value ?? "");
                    break;

                case ResponseBody.Stream stream:
                    await WriteStreamAsync(context, stream.Values);
                    break;

                case ResponseBody.File file:
                    context.Response.ContentLength = file.Content.Length;
                    await context.Response.Body.WriteAsync(file.Content);
                    break;

                default:
                    throw new InvalidOperationException($"Unsupported response body type: {_response.Content.GetType().Name}");
            }
        }

        private static async Task WriteStreamAsync(HttpContext context, IAsyncEnumerable<object> stream)
        {
            await foreach (var item in stream.WithCancellation(context.RequestAborted))
            {
                await JsonSerializer.SerializeAsync(context.Response.Body, item, cancellationToken: context.RequestAborted);
                await context.Response.Body.WriteAsync(Encoding.UTF8.GetBytes("\n"), context.RequestAborted);
                await context.Response.Body.FlushAsync(context.RequestAborted);
            }
        }
    }
}
