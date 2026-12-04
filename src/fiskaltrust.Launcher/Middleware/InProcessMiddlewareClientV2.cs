using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.Api.PosSystem.Core.Models;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Connects the PosSystem API core to a v2 queue (<see cref="POSV2"/>) that runs in this process. The v1 operations
    /// report an error, the same way the http client of the local helper does when the middleware doesn't serve them.
    /// </summary>
    public class InProcessMiddlewareClientV2 : IMiddlewareClient
    {
        private const string NotServed = "The queue of this cashbox does not serve the v1 api.";

        private readonly POSV2 _posV2;

        public InProcessMiddlewareClientV2(POSV2 posV2)
        {
            _posV2 = posV2;
        }

        public async Task<(ifPOS.v2.EchoResponse?, string? error)> EchoV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.EchoRequest request)
        {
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

        public async Task<(ifPOS.v2.ReceiptResponse?, string? error)> SignV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.ReceiptRequest request)
        {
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

        public async Task<(Stream? data, string? contentType, string? error)> JournalV2Async(MiddlewareRequestOptions requestOptions, ifPOS.v2.JournalRequest request)
        {
            try
            {
                var (contentType, pipeReader) = await _posV2.Journal(JsonSerializer.Serialize(request));
                return (pipeReader.AsStream(), contentType.ToString(), null);
            }
            catch (Exception ex)
            {
                return (null, null, ex.Message);
            }
        }

        public Task<(ifPOS.v1.EchoResponse?, string? error)> EchoAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.EchoRequest request)
            => Task.FromResult<(ifPOS.v1.EchoResponse?, string? error)>((null, NotServed));

        public Task<(ifPOS.v1.ReceiptResponse?, string? error)> SignAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.ReceiptRequest request)
            => Task.FromResult<(ifPOS.v1.ReceiptResponse?, string? error)>((null, NotServed));

        public Task<(Stream? data, string? contentType, string? error)> JournalAsync(MiddlewareRequestOptions requestOptions, ifPOS.v1.JournalRequest request)
            => Task.FromResult<(Stream? data, string? contentType, string? error)>((null, null, NotServed));
    }
}
