using System.Buffers;
using System.Text;
using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.Api.PosSystem.Core.Models;
using fiskaltrust.ifPOS.v1;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Connects the PosSystem API core to the queue that runs in this process. Depending on the version of the queue,
    /// either the v1 (<see cref="IPOS"/>) or the v2 (<see cref="POSV2"/>) endpoints are served. The other version's
    /// operations report an error, the same way the http client of the local helper does when the middleware doesn't serve them.
    /// </summary>
    public class InProcessMiddlewareClient : IMiddlewareClient
    {
        private readonly IPOS? _pos;
        private readonly POSV2? _posV2;

        private InProcessMiddlewareClient(IPOS? pos, POSV2? posV2)
        {
            _pos = pos;
            _posV2 = posV2;
        }

        public static InProcessMiddlewareClient FromV1(IPOS pos) => new(pos, null);
        public static InProcessMiddlewareClient FromV2(POSV2 posV2) => new(null, posV2);

        public async Task<(ifPOS.v1.EchoResponse?, string? error)> EchoAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.EchoRequest request)
        {
            if (_pos is null)
            {
                return (null, "The queue of this cashbox does not serve the v1 api.");
            }

            try
            {
                return (await _pos.EchoAsync(request), null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        public async Task<(ifPOS.v2.EchoResponse?, string? error)> EchoV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.EchoRequest request)
        {
            if (_posV2 is null)
            {
                return (null, "The queue of this cashbox does not serve the v2 api.");
            }

            try
            {
                var response = JsonSerializer.Deserialize<ifPOS.v2.EchoResponse>(await _posV2.Echo(JsonSerializer.Serialize(request)));
                return (response, null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        public async Task<(byte[]?, string? contentType, string? error)> JournalAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.JournalRequest request)
        {
            if (_pos is null)
            {
                return (null, null, "The queue of this cashbox does not serve the v1 api.");
            }

            try
            {
                var bytes = new List<byte>();
                await foreach (var response in _pos.JournalAsync(request))
                {
                    bytes.AddRange(response.Chunk);
                }

                return (bytes.ToArray(), GetContentType(bytes), null);
            }
            catch (Exception ex)
            {
                return (null, null, ex.Message);
            }
        }

        public async Task<(byte[]?, string? contentType, string? error)> JournalV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.JournalRequest request)
        {
            if (_posV2 is null)
            {
                return (null, null, "The queue of this cashbox does not serve the v2 api.");
            }

            try
            {
                var (_, pipeReader) = await _posV2.Journal(JsonSerializer.Serialize(request));
                var bytes = new List<byte>();

                try
                {
                    while (true)
                    {
                        var result = await pipeReader.ReadAsync();
                        var buffer = result.Buffer;

                        bytes.AddRange(buffer.ToArray());

                        // Mark the whole buffer as consumed. Advancing only the "examined" position keeps the bytes in the
                        // pipe, so every following read would hand out the same data again.
                        pipeReader.AdvanceTo(buffer.End);

                        if (result.IsCompleted)
                        {
                            break;
                        }
                    }
                }
                finally
                {
                    await pipeReader.CompleteAsync();
                }

                return (bytes.ToArray(), GetContentType(bytes), null);
            }
            catch (Exception ex)
            {
                return (null, null, ex.Message);
            }
        }

        public async Task<(ifPOS.v1.ReceiptResponse?, string? error)> SignAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.ReceiptRequest request)
        {
            if (_pos is null)
            {
                return (null, "The queue of this cashbox does not serve the v1 api.");
            }

            try
            {
                return (await _pos.SignAsync(request), null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        public async Task<(ifPOS.v2.ReceiptResponse?, string? error)> SignV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.ReceiptRequest request)
        {
            if (_posV2 is null)
            {
                return (null, "The queue of this cashbox does not serve the v2 api.");
            }

            try
            {
                var response = JsonSerializer.Deserialize<ifPOS.v2.ReceiptResponse>(await _posV2.Sign(JsonSerializer.Serialize(request)));
                return (response, null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        private static string GetContentType(List<byte> bytes)
            => Encoding.UTF8.GetString(bytes.Take(5).ToArray()).StartsWith("<?xml") ? "application/xml" : "application/json";
    }
}
