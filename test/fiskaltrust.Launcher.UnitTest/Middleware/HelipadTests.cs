using System.Net;
using System.Text;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.Api.PosSystem.Core.Models;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Launcher.Middleware.Helipad;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    public class HelipadHelperConfigurationTests
    {
        [Fact]
        public void FromDictionary_Null_ShouldUseDefaults()
        {
            var configuration = HelipadHelperConfiguration.FromDictionary(null);

            configuration.MaxReadCount.Should().Be(10000);
            configuration.StartRecordCount.Should().Be(1000);
            configuration.RecordCountJournalDE.Should().Be(1);
            configuration.MaxJournalChunkSize.Should().Be(1024 * 1024);
            configuration.Interval.Should().Be(TimeSpan.FromMinutes(5));
        }

        [Fact]
        public void FromDictionary_Interval_ShouldBeReadInSeconds()
        {
            HelipadHelperConfiguration.FromDictionary(new Dictionary<string, object> { ["Interval"] = 15 }).Interval.Should().Be(TimeSpan.FromSeconds(15));
            HelipadHelperConfiguration.FromDictionary(new Dictionary<string, object> { ["interval"] = "20" }).Interval.Should().Be(TimeSpan.FromSeconds(20));
        }

        [Theory]
        [InlineData("0")]
        [InlineData("-3")]
        [InlineData("abc")]
        public void FromDictionary_InvalidInterval_ShouldUseTheDefault(string interval)
        {
            HelipadHelperConfiguration.FromDictionary(new Dictionary<string, object> { ["interval"] = interval }).Interval.Should().Be(TimeSpan.FromMinutes(5));
        }

        [Fact]
        public void FromDictionary_ValidAndInvalidValues_ShouldOnlyTakeValidOnesCaseInsensitively()
        {
            var configuration = HelipadHelperConfiguration.FromDictionary(new Dictionary<string, object>
            {
                ["MaxJournalChunkSize"] = "2048",
                ["maxrecordcount"] = 500,
                ["startrecordcount"] = "-5",
                ["recordcountjournalde"] = "abc",
            });

            configuration.MaxJournalChunkSize.Should().Be(2048);
            configuration.MaxReadCount.Should().Be(500);
            configuration.StartRecordCount.Should().Be(1000);
            configuration.RecordCountJournalDE.Should().Be(1);
        }
    }

    public class HelipadServiceTests
    {
        private class RecordingHandler : HttpMessageHandler
        {
            public List<(HttpRequestMessage Request, string Body)> Requests { get; } = new();
            public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = _ => new HttpResponseMessage(HttpStatusCode.OK);

            protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            {
                Requests.Add((request, request.Content is null ? "" : await request.Content.ReadAsStringAsync(cancellationToken)));
                return Respond(request);
            }
        }

        private static readonly Guid _cashBoxId = Guid.NewGuid();
        private static readonly Guid _queueId = Guid.NewGuid();

        private static (HelipadService, RecordingHandler) Create()
        {
            var handler = new RecordingHandler();
            return (new HelipadService(new HttpClient(handler), new Uri("https://helipad.example.com"), _cashBoxId, "token", _queueId), handler);
        }

        [Fact]
        public async Task GetPointerAsync_ShouldRequestThePointerOfTheQueueWithCredentials()
        {
            var (service, handler) = Create();
            handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("42") };

            var pointer = await service.GetPointerAsync("queueitem");

            pointer.Should().Be(42);
            var request = handler.Requests.Single().Request;
            request.Method.Should().Be(HttpMethod.Get);
            request.RequestUri.Should().Be(new Uri($"https://helipad.example.com/api/service/queueitem/pointer/{_queueId}"));
            request.Headers.GetValues("cashboxid").Should().Equal(_cashBoxId.ToString());
            request.Headers.GetValues("accesstoken").Should().Equal("token");
            request.Headers.GetValues("version").Should().Equal("v0");
        }

        [Fact]
        public async Task GetPointerAsync_Failure_ShouldThrowHelipadExceptionWithStatusCode()
        {
            var (service, handler) = Create();
            handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.Unauthorized) { Content = new StringContent("nope") };

            var act = () => service.GetPointerAsync("queueitem");

            (await act.Should().ThrowAsync<HelipadException>()).Which.StatusCode.Should().Be(HttpStatusCode.Unauthorized);
        }

        [Fact]
        public async Task UploadDataAsync_ShouldPutTheDataToTheEntityOfTheQueue()
        {
            var (service, handler) = Create();

            await service.UploadDataAsync(new MemoryStream(Encoding.UTF8.GetBytes("[1,2]")), "receiptjournal");

            var (request, body) = handler.Requests.Single();
            request.Method.Should().Be(HttpMethod.Put);
            request.RequestUri.Should().Be(new Uri($"https://helipad.example.com/api/service/receiptjournal/{_queueId}"));
            request.Content!.Headers.ContentType!.MediaType.Should().Be("application/json");
            body.Should().Be("[1,2]");
        }

        [Fact]
        public async Task UploadConfigurationItemAsync_ShouldPutTheItem()
        {
            var (service, handler) = Create();

            await service.UploadConfigurationItemAsync("queue", "{\"a\":1.50}");

            var (request, body) = handler.Requests.Single();
            request.Method.Should().Be(HttpMethod.Put);
            request.RequestUri.Should().Be(new Uri("https://helipad.example.com/api/service/queue"));
            body.Should().Be("{\"a\":1.50}");
        }

        [Fact]
        public async Task UploadConfigurationItemAsync_UnexpectedStatus_ShouldThrow()
        {
            var (service, handler) = Create();
            handler.Respond = _ => new HttpResponseMessage(HttpStatusCode.InternalServerError);

            var act = () => service.UploadConfigurationItemAsync("queue", "{}");

            await act.Should().ThrowAsync<HelipadException>();
        }
    }

    public class HelipadUploaderTests
    {
        private static readonly Guid _cashBoxId = Guid.NewGuid();
        private static readonly LauncherConfiguration _launcher = new() { CashboxId = _cashBoxId, AccessToken = "token" };

        private static (Stream?, string?, string?) Journal(string content) => (new MemoryStream(Encoding.UTF8.GetBytes(content)), "application/json", null);

        private static (HelipadUploader Uploader, Mock<IMiddlewareClient> Client, Mock<IHelipadService> Service, HelipadHelperConfiguration Configuration) Create(TimeSpan? interval = null)
        {
            var client = new Mock<IMiddlewareClient>();
            client.Setup(c => c.EchoAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.EchoRequest>())).ReturnsAsync((new ifPOS.v1.EchoResponse { Message = "Hello World!" }, null));
            client.Setup(c => c.JournalAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.JournalRequest>())).ReturnsAsync(() => Journal(string.Empty));
            client.Setup(c => c.JournalV2Async(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v2.JournalRequest>())).ReturnsAsync(() => Journal(string.Empty));

            var service = new Mock<IHelipadService>();
            var configuration = new HelipadHelperConfiguration();
            if (interval is not null)
            {
                configuration.Interval = interval.Value;
            }
            var provider = new Mock<IMiddlewareClientProvider>();
            provider.SetupGet(p => p.Client).Returns(client.Object);
            return (new HelipadUploader(provider.Object, service.Object, configuration, _launcher, NullLogger.Instance), client, service, configuration);
        }

        private static void VerifyEchoV1(Mock<IMiddlewareClient> client, Times times)
            => client.Verify(c => c.EchoAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.EchoRequest>()), times);

        [Fact]
        public async Task StartAsync_ShouldUploadEveryIntervalAndStopOnStopAsync()
        {
            var (uploader, client, _, _) = Create(TimeSpan.FromMilliseconds(20));
            var echoes = 0;
            var twice = new TaskCompletionSource();
            client.Setup(c => c.EchoAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.EchoRequest>()))
                .Callback(() =>
                {
                    if (Interlocked.Increment(ref echoes) == 2)
                    {
                        twice.TrySetResult();
                    }
                })
                .ReturnsAsync((new ifPOS.v1.EchoResponse { Message = "Hello World!" }, null));

            await uploader.StartAsync(CancellationToken.None);
            await twice.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await uploader.StopAsync(CancellationToken.None);

            uploader.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
        }

        [Fact]
        public async Task StartAsync_FailingUpload_ShouldBeRetriedByTheNextTickAndNotStopTheUploader()
        {
            var (uploader, client, _, _) = Create(TimeSpan.FromMilliseconds(20));
            var echoes = 0;
            var retried = new TaskCompletionSource();
            client.Setup(c => c.EchoAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.EchoRequest>()))
                .Returns(() =>
                {
                    if (Interlocked.Increment(ref echoes) == 1)
                    {
                        throw new InvalidOperationException("down");
                    }

                    retried.TrySetResult();
                    return Task.FromResult<(ifPOS.v1.EchoResponse?, string?)>((new ifPOS.v1.EchoResponse { Message = "Hello World!" }, null));
                });

            await uploader.StartAsync(CancellationToken.None);
            await retried.Task.WaitAsync(TimeSpan.FromSeconds(5));
            await uploader.StopAsync(CancellationToken.None);

            uploader.ExecuteTask!.IsCompletedSuccessfully.Should().BeTrue();
        }

        [Fact]
        public async Task StartAsync_ShouldNotUploadBeforeTheFirstInterval()
        {
            var (uploader, client, _, _) = Create(TimeSpan.FromMinutes(5));

            await uploader.StartAsync(CancellationToken.None);
            VerifyEchoV1(client, Times.Never());
            await uploader.StopAsync(CancellationToken.None);
        }

        [Fact]
        public async Task StopAsync_ShouldUploadOnceMoreBeforeStopping()
        {
            var (uploader, client, _, _) = Create(TimeSpan.FromMinutes(5));
            await uploader.StartAsync(CancellationToken.None);

            await uploader.StopAsync(CancellationToken.None);

            VerifyEchoV1(client, Times.Once());
            // Not IsCompletedSuccessfully: the host may cancel the task before the periodic loop ever began, which is fine.
            uploader.ExecuteTask!.IsCompleted.Should().BeTrue();
        }

        [Fact]
        public async Task StopAsync_FailingFinalUpload_ShouldNotThrow()
        {
            var (uploader, client, _, _) = Create(TimeSpan.FromMinutes(5));
            client.Setup(c => c.EchoAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.EchoRequest>())).ThrowsAsync(new InvalidOperationException("down"));
            await uploader.StartAsync(CancellationToken.None);

            await FluentActions.Awaiting(() => uploader.StopAsync(CancellationToken.None)).Should().NotThrowAsync();

            VerifyEchoV1(client, Times.Once());
        }

        [Fact]
        public async Task StopAsync_NeverStarted_ShouldNotUpload()
        {
            var (uploader, client, _, _) = Create();

            await uploader.StopAsync(CancellationToken.None);

            VerifyEchoV1(client, Times.Never());
        }

        [Fact]
        public async Task StopAsync_ShutdownTimeoutReached_ShouldGiveUpTheFinalUploadWithoutThrowing()
        {
            var (uploader, _, service, _) = Create(TimeSpan.FromMinutes(5));
            service.Setup(s => s.GetPointerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
                .Returns<string, CancellationToken>(async (_, token) =>
                {
                    await Task.Delay(Timeout.Infinite, token);
                    return 0;
                });
            await uploader.StartAsync(CancellationToken.None);
            using var shutdownTimeout = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

            await FluentActions.Awaiting(() => uploader.StopAsync(shutdownTimeout.Token)).Should().NotThrowAsync();
        }

        [Fact]
        public void Constructor_ShouldNotReadTheClient()
        {
            // The host constructs all hosted services before it starts the first one, so the client does not exist yet.
            var provider = new Mock<IMiddlewareClientProvider>();
            _ = new HelipadUploader(provider.Object, Mock.Of<IHelipadService>(), new HelipadHelperConfiguration(), _launcher, NullLogger.Instance);

            provider.VerifyGet(p => p.Client, Times.Never());
        }


        [Fact]
        public async Task ProcessUploadAsync_ShouldRequestWithTheCashBoxIdAndAccessTokenOfTheLauncher()
        {
            var (uploader, client, _, _) = Create();

            await uploader.ProcessUploadAsync();

            client.Verify(c => c.EchoAsync(It.Is<MiddlewareRequestOptions>(o => o.CashBoxID == _cashBoxId && o.AccessToken == "token"), It.IsAny<ifPOS.v1.EchoRequest>()), Times.Once());
            client.Verify(c => c.JournalAsync(It.Is<MiddlewareRequestOptions>(o => o.CashBoxID == _cashBoxId && o.AccessToken == "token"), It.IsAny<ifPOS.v1.JournalRequest>()), Times.AtLeastOnce());
        }

        [Fact]
        public async Task ProcessUploadAsync_ShouldReadEachEntityAfterItsPointer()
        {
            var (uploader, client, service, configuration) = Create();
            service.Setup(s => s.GetPointerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(10);

            await uploader.ProcessUploadAsync();

            client.Verify(c => c.JournalAsync(It.IsAny<MiddlewareRequestOptions>(), It.Is<ifPOS.v1.JournalRequest>(r => r.ftJournalType == 0x03 && r.From == 11 && r.To == -1000 && r.MaxChunkSize == configuration.MaxJournalChunkSize)), Times.Once());
            client.Verify(c => c.JournalAsync(It.IsAny<MiddlewareRequestOptions>(), It.Is<ifPOS.v1.JournalRequest>(r => r.ftJournalType == 0x4445 && r.From == 11 && r.To == -1)), Times.Once());
            service.Verify(s => s.UploadDataAsync(It.IsAny<Stream>(), It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
        }

        [Fact]
        public async Task ProcessUploadAsync_JournalData_ShouldBeUploaded()
        {
            var (uploader, client, service, _) = Create();
            client.Setup(c => c.JournalAsync(It.IsAny<MiddlewareRequestOptions>(), It.Is<ifPOS.v1.JournalRequest>(r => r.ftJournalType == 0x03))).ReturnsAsync(Journal("[{\"ftQueueItemId\":1}]"));
            var pointer = 0;
            service.Setup(s => s.GetPointerAsync("queueitem", It.IsAny<CancellationToken>())).ReturnsAsync(() => pointer);
            service.Setup(s => s.GetPointerAsync(It.Is<string>(e => e != "queueitem"), It.IsAny<CancellationToken>())).ReturnsAsync(0);
            string? uploaded = null;
            service.Setup(s => s.UploadDataAsync(It.IsAny<Stream>(), "queueitem", It.IsAny<CancellationToken>()))
                .Callback<Stream, string, CancellationToken>((stream, _, _) =>
                {
                    uploaded = new StreamReader(stream).ReadToEnd();
                    pointer = 1;
                })
                .Returns(Task.CompletedTask);

            await uploader.ProcessUploadAsync();

            uploaded.Should().Be("[{\"ftQueueItemId\":1}]");
        }

        [Fact]
        public async Task ProcessUploadAsync_ConfigurationJournal_ShouldUploadEachListItemToItsPath()
        {
            var (uploader, client, service, _) = Create();
            client.Setup(c => c.JournalAsync(It.IsAny<MiddlewareRequestOptions>(), It.Is<ifPOS.v1.JournalRequest>(r => r.ftJournalType == 0xFF))).ReturnsAsync(Journal(
                "{\"QueueList\":[{\"ftQueueId\":\"a\",\"x\":1.10}],\"QueueDEList\":[],\"SignaturCreationUnitDEList\":[{\"id\":1},{\"id\":2}],\"queueATList\":[{\"id\":3}]}"));

            await uploader.ProcessUploadAsync();

            service.Verify(s => s.UploadConfigurationItemAsync("queue", "{\"ftQueueId\":\"a\",\"x\":1.10}", It.IsAny<CancellationToken>()), Times.Once());
            service.Verify(s => s.UploadConfigurationItemAsync("queueat", "{\"id\":3}", It.IsAny<CancellationToken>()), Times.Once());
            service.Verify(s => s.UploadConfigurationItemAsync("signaturcreationunitde", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(2));
            service.Verify(s => s.UploadConfigurationItemAsync("queuede", It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Never());
        }

        [Fact]
        public async Task ProcessUploadAsync_FailingEntity_ShouldHalveItsRecordCountAndContinue()
        {
            var (uploader, _, service, configuration) = Create();
            service.Setup(s => s.GetPointerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ThrowsAsync(new HelipadException("nope", HttpStatusCode.BadGateway));

            await uploader.ProcessUploadAsync();

            configuration.StartRecordCount.Should().BeLessThan(1000);
            configuration.RecordCountJournalDE.Should().Be(1);
            service.Verify(s => s.GetPointerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()), Times.Exactly(6));
        }

        [Fact]
        public async Task ProcessUploadAsync_JournalError_ShouldBeTreatedLikeAFailingEntity()
        {
            var (uploader, client, service, configuration) = Create();
            client.Setup(c => c.JournalAsync(It.IsAny<MiddlewareRequestOptions>(), It.Is<ifPOS.v1.JournalRequest>(r => r.ftJournalType == 0x03))).ReturnsAsync((null, null, "boom"));

            await uploader.ProcessUploadAsync();

            configuration.StartRecordCount.Should().BeLessThan(1000);
            service.Verify(s => s.UploadDataAsync(It.IsAny<Stream>(), "queueitem", It.IsAny<CancellationToken>()), Times.Never());
        }

        [Fact]
        public async Task ProcessUploadAsync_Success_ShouldGraduallyIncreaseTheRecordCount()
        {
            var (uploader, _, _, configuration) = Create();

            await uploader.ProcessUploadAsync();

            configuration.StartRecordCount.Should().Be(1050);
        }

        [Fact]
        public async Task ProcessUploadAsync_BothEchosFail_ShouldThrowAndNotRead()
        {
            var (uploader, client, _, _) = Create();
            client.Setup(c => c.EchoAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.EchoRequest>())).ReturnsAsync((null, "no v1"));
            client.Setup(c => c.EchoV2Async(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v2.EchoRequest>())).ReturnsAsync((null, "no v2"));

            await FluentActions.Awaiting(() => uploader.ProcessUploadAsync()).Should().ThrowAsync<InvalidOperationException>();

            client.Verify(c => c.JournalAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.JournalRequest>()), Times.Never());
            client.Verify(c => c.JournalV2Async(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v2.JournalRequest>()), Times.Never());
        }

        [Fact]
        public async Task ProcessUploadAsync_V1EchoErrors_ShouldFallBackToV2AndReadThroughTheV2Journal()
        {
            var (uploader, client, service, _) = Create();
            client.Setup(c => c.EchoAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.EchoRequest>())).ReturnsAsync((null, "The queue of this cashbox does not serve the v1 api."));
            client.Setup(c => c.EchoV2Async(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v2.EchoRequest>())).ReturnsAsync((new ifPOS.v2.EchoResponse { Message = "Hello World!" }, null));
            service.Setup(s => s.GetPointerAsync(It.IsAny<string>(), It.IsAny<CancellationToken>())).ReturnsAsync(10);

            await uploader.ProcessUploadAsync();

            client.Verify(c => c.JournalAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.JournalRequest>()), Times.Never());
            client.Verify(c => c.JournalV2Async(It.IsAny<MiddlewareRequestOptions>(), It.Is<ifPOS.v2.JournalRequest>(r => (long)r.ftJournalType == 0x03 && r.From == 11 && r.To == -1000)), Times.Once());
            client.Verify(c => c.JournalV2Async(It.IsAny<MiddlewareRequestOptions>(), It.Is<ifPOS.v2.JournalRequest>(r => (long)r.ftJournalType == 0xFF)), Times.Once());
        }

        [Fact]
        public async Task ProcessUploadAsync_V2_ShouldTryV1OnlyOnceAndRememberTheVersion()
        {
            var (uploader, client, _, _) = Create();
            client.Setup(c => c.EchoAsync(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v1.EchoRequest>())).ReturnsAsync((null, "no v1"));
            client.Setup(c => c.EchoV2Async(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v2.EchoRequest>())).ReturnsAsync((new ifPOS.v2.EchoResponse { Message = "Hello World!" }, null));

            await uploader.ProcessUploadAsync();
            await uploader.ProcessUploadAsync();

            VerifyEchoV1(client, Times.Once());
            client.Verify(c => c.EchoV2Async(It.IsAny<MiddlewareRequestOptions>(), It.IsAny<ifPOS.v2.EchoRequest>()), Times.Exactly(2));
        }
    }
}
