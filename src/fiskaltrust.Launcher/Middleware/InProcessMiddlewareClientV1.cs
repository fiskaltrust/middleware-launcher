using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.Api.PosSystem.Core.Models;
using fiskaltrust.ifPOS.v1;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Connects the PosSystem API core to a v1 queue (<see cref="IPOS"/>) that runs in this process. The v2 operations
    /// report an error, the same way the http client of the local helper does when the middleware doesn't serve them.
    /// </summary>
    public class InProcessMiddlewareClientV1 : IMiddlewareClient
    {
        private const string NotServed = "The queue of this cashbox does not serve the v2 api.";

        private readonly IPOS _pos;

        public InProcessMiddlewareClientV1(IPOS pos)
        {
            _pos = pos;
        }

        public async Task<(ifPOS.v1.EchoResponse?, string? error)> EchoAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.EchoRequest request)
        {
            try
            {
                return (await _pos.EchoAsync(request), null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        public async Task<(ifPOS.v1.ReceiptResponse?, string? error)> SignAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.ReceiptRequest request)
        {
            try
            {
                return (await _pos.SignAsync(request), null);
            }
            catch (Exception ex)
            {
                return (null, ex.Message);
            }
        }

        public async Task<(Stream? data, string? contentType, string? error)> JournalAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.JournalRequest request)
        {
            var stream = new MemoryStream();
            try
            {
                await foreach (var response in _pos.JournalAsync(request))
                {
                    await stream.WriteAsync(response.Chunk.ToArray());
                }

                stream.Position = 0;
                return (stream, "application/octet-stream", null);
            }
            catch (Exception ex)
            {
                return (null, null, ex.Message);
            }
        }

        public Task<(ifPOS.v2.EchoResponse?, string? error)> EchoV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.EchoRequest request)
            => Task.FromResult<(ifPOS.v2.EchoResponse?, string? error)>((null, NotServed));

        public Task<(ifPOS.v2.ReceiptResponse?, string? error)> SignV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.ReceiptRequest request)
            => Task.FromResult<(ifPOS.v2.ReceiptResponse?, string? error)>((null, NotServed));

        public Task<(Stream? data, string? contentType, string? error)> JournalV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.JournalRequest request)
            => Task.FromResult<(Stream? data, string? contentType, string? error)>((null, null, NotServed));
    }
}
