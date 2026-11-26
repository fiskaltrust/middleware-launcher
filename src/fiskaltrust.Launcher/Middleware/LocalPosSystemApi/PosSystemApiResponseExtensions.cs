using System.Text;
using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core.Models;
using Microsoft.AspNetCore.Http;

public static class PosSystemApiResponseExtensions
{
    public static IResult ToHttpResult(this PosSystemApiResponse response)
    {
        return new PosSystemApiHttpResult(response);
    }
}
class PosSystemApiHttpResult : IResult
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
        if (_response.Content is null) return;
       switch (_response.Content)
            {
                case ResponseBody.Text text:
                    context.Response.ContentLength = Encoding.UTF8.GetByteCount(text.Value ?? "");
                    await context.Response.WriteAsync(text.Value ?? "");
                    break;

                case ResponseBody.AsyncSequence sequence:
                    await WriteAsyncSequenceAsync(context, sequence.Values);
                    break;

                case ResponseBody.Bytes bytes:
                    context.Response.ContentLength = bytes.Content.Length;
                    await context.Response.Body.WriteAsync(bytes.Content);
                    break;
                case ResponseBody.ByteStream byteStream:
                    await WriteByteStreamAsync(context, byteStream.Content);
                    break;
                default:
                    throw new InvalidOperationException(
                        $"Unsupported response body type: {_response.Content.GetType().Name}");
            }
    }
    private static async Task WriteByteStreamAsync(HttpContext context, Stream stream)
        {
            using (stream)
            {
                var buffer = new byte[64 * 1024];
                int bytesRead;
                while ((bytesRead = await stream.ReadAsync(buffer.AsMemory(), context.RequestAborted)) != 0)
                {
                    await context.Response.Body.WriteAsync(buffer.AsMemory(0, bytesRead), context.RequestAborted);
                    await context.Response.Body.FlushAsync(context.RequestAborted);
                }
            }
        }
        private static async Task WriteAsyncSequenceAsync(
           HttpContext context,
           IAsyncEnumerable<object> items)
        {
            await foreach (var item in items.WithCancellation(context.RequestAborted))
            {
                await JsonSerializer.SerializeAsync(
                    context.Response.Body,
                    item,
                    cancellationToken: context.RequestAborted);

                await context.Response.Body.WriteAsync(
                    Encoding.UTF8.GetBytes("\n"),
                    context.RequestAborted);

                await context.Response.Body.FlushAsync(context.RequestAborted);
            }
        }
}
