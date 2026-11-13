using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;

namespace fiskaltrust.Launcher.IntegrationTest.Download
{
    /// <summary>Replaces the <see cref="HttpMessageHandler"/> of an <see cref="HttpClient"/> in tests and counts the requests it receives.</summary>
    internal sealed class StubHttpMessageHandler : HttpMessageHandler
    {
        private readonly Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> _send;
        private int _callCount;

        public StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> send)
        {
            _send = send;
        }

        public int CallCount => Volatile.Read(ref _callCount);

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _callCount);
            return _send(request, cancellationToken);
        }
    }
}
