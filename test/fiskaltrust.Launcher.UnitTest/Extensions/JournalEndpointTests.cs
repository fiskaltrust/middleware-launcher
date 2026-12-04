using System.Net;
using fiskaltrust.ifPOS.v1;
using fiskaltrust.Launcher.Extensions;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.Logging;

namespace fiskaltrust.Launcher.UnitTest.Extensions
{
    public class JournalEndpointTests
    {
        private static readonly TimeSpan _timeout = TimeSpan.FromSeconds(30);

        private class JournalPos : IPOS
        {
            private readonly byte[][] _chunks;
            private readonly Exception? _failureBeforeFirstChunk;
            private readonly Exception? _failureAfterFirstChunk;
            private readonly Task _failureAfterFirstChunkGate;
            private readonly TaskCompletionSource _completed = new(TaskCreationOptions.RunContinuationsAsynchronously);
            private int _runs;
            private int _completedRuns;
            private int _yielded;

            public JournalPos(byte[][] chunks, Exception? failureBeforeFirstChunk = null, Exception? failureAfterFirstChunk = null, Task? failureAfterFirstChunkGate = null)
            {
                _chunks = chunks;
                _failureBeforeFirstChunk = failureBeforeFirstChunk;
                _failureAfterFirstChunk = failureAfterFirstChunk;
                _failureAfterFirstChunkGate = failureAfterFirstChunkGate ?? Task.CompletedTask;
            }

            public int Runs => _runs;

            public int CompletedRuns => _completedRuns;

            public int Yielded => _yielded;

            public Task Completed => _completed.Task;

            public async IAsyncEnumerable<JournalResponse> JournalAsync(JournalRequest request)
            {
                Interlocked.Increment(ref _runs);
                try
                {
                    await Task.Yield();
                    if (_failureBeforeFirstChunk is not null)
                    {
                        throw _failureBeforeFirstChunk;
                    }

                    for (var i = 0; i < _chunks.Length; i++)
                    {
                        if (i == 1 && _failureAfterFirstChunk is not null)
                        {
                            await _failureAfterFirstChunkGate;
                            throw _failureAfterFirstChunk;
                        }
                        Interlocked.Increment(ref _yielded);
                        yield return new JournalResponse { Chunk = _chunks[i].ToList() };
                    }
                }
                finally
                {
                    Interlocked.Increment(ref _completedRuns);
                    _completed.TrySetResult();
                }
            }

            public IAsyncResult BeginEcho(string message, AsyncCallback callback, object state) => throw new NotImplementedException();
            public IAsyncResult BeginJournal(long ftJournalType, long from, long to, AsyncCallback callback, object state) => throw new NotImplementedException();
            public IAsyncResult BeginSign(ifPOS.v0.ReceiptRequest data, AsyncCallback callback, object state) => throw new NotImplementedException();
            public string Echo(string message) => throw new NotImplementedException();
            public Task<EchoResponse> EchoAsync(EchoRequest message) => throw new NotImplementedException();
            public string EndEcho(IAsyncResult result) => throw new NotImplementedException();
            public Stream EndJournal(IAsyncResult result) => throw new NotImplementedException();
            public ifPOS.v0.ReceiptResponse EndSign(IAsyncResult result) => throw new NotImplementedException();
            public Stream Journal(long ftJournalType, long from, long to) => throw new NotImplementedException();
            public ifPOS.v0.ReceiptResponse Sign(ifPOS.v0.ReceiptRequest data) => throw new NotImplementedException();
            public Task<ReceiptResponse> SignAsync(ReceiptRequest request) => throw new NotImplementedException();
        }

        private static async Task<WebApplication> StartAsync(IPOS pos)
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            builder.Logging.ClearProviders();
            var app = builder.Build();
            app.AddQueueEndpoints(pos);
            await app.StartAsync();
            return app;
        }

        private static readonly HttpClient _client = new();

        private static async Task<HttpResponseMessage> PostJournalAsync(WebApplication app, CancellationToken cancellationToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, new Uri(new Uri(app.Urls.First()), "json/v0/Journal?type=4919338167972134914"));
            return await _client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken);
        }

        private static byte[][] Chunks() => new[]
        {
            new byte[] { 1, 2, 3 },
            new byte[] { 4, 5 },
            new byte[] { 6, 7, 8, 9 }
        };

        [Fact]
        public async Task Journal_ShouldRunTheJournalOfTheQueueOnce()
        {
            var pos = new JournalPos(Chunks());
            await using var app = await StartAsync(pos);
            using var cts = new CancellationTokenSource(_timeout);

            using var response = await PostJournalAsync(app, cts.Token);
            var content = await response.Content.ReadAsByteArrayAsync(cts.Token);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            content.Should().Equal(Chunks().SelectMany(x => x));
            pos.Runs.Should().Be(1);
        }

        [Fact]
        public async Task Journal_ShouldDisposeTheJournalBeforeTheResponseEnds()
        {
            var pos = new JournalPos(Chunks());
            await using var app = await StartAsync(pos);
            using var cts = new CancellationTokenSource(_timeout);

            using var response = await PostJournalAsync(app, cts.Token);
            await response.Content.ReadAsByteArrayAsync(cts.Token);

            pos.CompletedRuns.Should().Be(pos.Runs);
        }

        [Fact]
        public async Task Journal_ClientAbortsTheDownload_ShouldStopAndDisposeTheJournal()
        {
            var chunks = Enumerable.Range(0, 200).Select(_ => new byte[100_000]).ToArray();
            var pos = new JournalPos(chunks);
            await using var app = await StartAsync(pos);
            using var cts = new CancellationTokenSource(_timeout);

            using (var response = await PostJournalAsync(app, cts.Token))
            {
                await using var content = await response.Content.ReadAsStreamAsync(cts.Token);
                (await content.ReadAsync(new byte[1024], cts.Token)).Should().BeGreaterThan(0);
            }

            await pos.Completed.WaitAsync(_timeout);
            pos.Yielded.Should().BeLessThan(chunks.Length);
            pos.CompletedRuns.Should().Be(1);
        }

        [Fact]
        public async Task Journal_EmptyJournal_ShouldReturnAnEmptyResponse()
        {
            var pos = new JournalPos(Array.Empty<byte[]>());
            await using var app = await StartAsync(pos);
            using var cts = new CancellationTokenSource(_timeout);

            using var response = await PostJournalAsync(app, cts.Token);
            var content = await response.Content.ReadAsByteArrayAsync(cts.Token);

            response.StatusCode.Should().Be(HttpStatusCode.OK);
            content.Should().BeEmpty();
            pos.Runs.Should().Be(1);
        }

        [Fact]
        public async Task Journal_FailureBeforeTheFirstChunk_ShouldReturnAnError()
        {
            var pos = new JournalPos(Chunks(), failureBeforeFirstChunk: new InvalidOperationException("journal failed"));
            await using var app = await StartAsync(pos);
            using var cts = new CancellationTokenSource(_timeout);

            using var response = await PostJournalAsync(app, cts.Token);

            response.StatusCode.Should().Be(HttpStatusCode.InternalServerError);
            pos.Runs.Should().Be(1);
            pos.CompletedRuns.Should().Be(1);
        }

        [Fact]
        public async Task Journal_FailureAfterTheFirstChunk_ShouldAbortTheResponse()
        {
            var responseStarted = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
            var pos = new JournalPos(Chunks(), failureAfterFirstChunk: new InvalidOperationException("journal failed"), failureAfterFirstChunkGate: responseStarted.Task);
            await using var app = await StartAsync(pos);
            using var cts = new CancellationTokenSource(_timeout);

            using var response = await PostJournalAsync(app, cts.Token);
            response.StatusCode.Should().Be(HttpStatusCode.OK);
            responseStarted.SetResult();
            var read = async () => await response.Content.ReadAsByteArrayAsync(cts.Token);

            await read.Should().ThrowAsync<Exception>().Where(e => e is HttpRequestException || e is IOException);
            cts.IsCancellationRequested.Should().BeFalse();
        }
    }
}
