using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.ifPOS.v1;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Middleware.Localization.v2.Interface;
using FluentAssertions;
using Moq;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    public class InProcessMiddlewareClientTests
    {
        private static IMiddlewareClient V1(Mock<IPOS> pos) => new InProcessMiddlewareClientV1(pos.Object);

        private static IMiddlewareClient V2(Func<string, Task<string>>? echo = null)
        {
            var queue = new Mock<IV2QueueBootstrapper>();
            queue.Setup(q => q.RegisterForSign()).Returns(_ => Task.FromResult("{}"));
            queue.Setup(q => q.RegisterForEcho()).Returns(echo ?? (_ => Task.FromResult("{}")));
            return new InProcessMiddlewareClientV2(new POSV2(queue.Object));
        }

        private static async IAsyncEnumerable<JournalResponse> Chunks(params byte[][] chunks)
        {
            foreach (var chunk in chunks)
            {
                yield return new JournalResponse { Chunk = chunk.ToList() };
                await Task.Yield();
            }
        }

        [Fact]
        public async Task EchoAsync_V1_ShouldReturnTheResponseOfTheQueue()
        {
            var pos = new Mock<IPOS>();
            pos.Setup(p => p.EchoAsync(It.IsAny<EchoRequest>())).ReturnsAsync((EchoRequest r) => new EchoResponse { Message = r.Message });

            var (response, error) = await V1(pos).EchoAsync(null!, new EchoRequest { Message = "hi" });

            error.Should().BeNull();
            response!.Message.Should().Be("hi");
        }

        [Fact]
        public async Task EchoAsync_V1_QueueThrows_ShouldReturnTheMessageAsError()
        {
            var pos = new Mock<IPOS>();
            pos.Setup(p => p.EchoAsync(It.IsAny<EchoRequest>())).ThrowsAsync(new InvalidOperationException("down"));

            var (response, error) = await V1(pos).EchoAsync(null!, new EchoRequest { Message = "hi" });

            response.Should().BeNull();
            error.Should().Be("down");
        }

        [Fact]
        public async Task SignAsync_V1_ShouldReturnTheResponseOfTheQueue()
        {
            var expected = new ReceiptResponse { cbReceiptReference = "ref" };
            var pos = new Mock<IPOS>();
            pos.Setup(p => p.SignAsync(It.IsAny<ReceiptRequest>())).ReturnsAsync(expected);

            var (response, error) = await V1(pos).SignAsync(null!, new ReceiptRequest());

            error.Should().BeNull();
            response.Should().BeSameAs(expected);
        }

        [Fact]
        public async Task JournalAsync_V1_ShouldConcatenateTheChunks()
        {
            var pos = new Mock<IPOS>();
            pos.Setup(p => p.JournalAsync(It.IsAny<JournalRequest>())).Returns(() => Chunks([1, 2], [3]));

            var (data, contentType, error) = await V1(pos).JournalAsync(null!, new JournalRequest());

            error.Should().BeNull();
            contentType.Should().Be("application/octet-stream");
            ((MemoryStream)data!).ToArray().Should().Equal(1, 2, 3);
        }

        [Fact]
        public async Task JournalAsync_V1_ShouldReturnAStreamPositionedAtTheStart()
        {
            var pos = new Mock<IPOS>();
            pos.Setup(p => p.JournalAsync(It.IsAny<JournalRequest>())).Returns(() => Chunks([1, 2], [3]));

            var (data, _, _) = await V1(pos).JournalAsync(null!, new JournalRequest());

            using var copy = new MemoryStream();
            await data!.CopyToAsync(copy);
            copy.ToArray().Should().Equal(1, 2, 3);
        }

        [Fact]
        public async Task JournalAsync_V1_ShouldPassTypeFromAndToToTheQueue()
        {
            JournalRequest? received = null;
            var pos = new Mock<IPOS>();
            pos.Setup(p => p.JournalAsync(It.IsAny<JournalRequest>())).Returns((JournalRequest r) => { received = r; return Chunks([1]); });

            await V1(pos).JournalAsync(null!, new JournalRequest { ftJournalType = 5, From = 10, To = 20, MaxChunkSize = 7 });

            received!.ftJournalType.Should().Be(5);
            received.From.Should().Be(10);
            received.To.Should().Be(20);
            received.MaxChunkSize.Should().Be(7);
        }


        [Fact]
        public async Task V1Operations_OfAV2Queue_ShouldReturnAnError()
        {
            var client = V2();

            (await client.EchoAsync(null!, new EchoRequest())).Should().Be(((EchoResponse?)null, "The queue of this cashbox does not serve the v1 api."));
            (await client.SignAsync(null!, new ReceiptRequest())).Should().Be(((ReceiptResponse?)null, "The queue of this cashbox does not serve the v1 api."));
            (await client.JournalAsync(null!, new JournalRequest())).Should().Be(((Stream?)null, (string?)null, "The queue of this cashbox does not serve the v1 api."));
        }

        [Fact]
        public async Task V2Operations_OfAV1Queue_ShouldReturnAnError()
        {
            var client = V1(new Mock<IPOS>());

            (await client.EchoV2Async(null!, new ifPOS.v2.EchoRequest())).Should().Be(((ifPOS.v2.EchoResponse?)null, "The queue of this cashbox does not serve the v2 api."));
            (await client.SignV2Async(null!, new ifPOS.v2.ReceiptRequest())).Should().Be(((ifPOS.v2.ReceiptResponse?)null, "The queue of this cashbox does not serve the v2 api."));
            (await client.JournalV2Async(null!, new ifPOS.v2.JournalRequest())).Should().Be(((Stream?)null, (string?)null, "The queue of this cashbox does not serve the v2 api."));
        }

        [Fact]
        public async Task EchoV2Async_ShouldPassTheRequestAsJsonAndReturnTheDeserializedResponse()
        {
            string? received = null;
            var client = V2(json =>
            {
                received = json;
                return Task.FromResult(JsonSerializer.Serialize(new ifPOS.v2.EchoResponse { Message = "pong" }));
            });

            var (response, error) = await client.EchoV2Async(null!, new ifPOS.v2.EchoRequest { Message = "ping" });

            error.Should().BeNull();
            response!.Message.Should().Be("pong");
            JsonSerializer.Deserialize<ifPOS.v2.EchoRequest>(received!)!.Message.Should().Be("ping");
        }

        [Fact]
        public async Task EchoV2Async_QueueThrows_ShouldReturnTheMessageAsError()
        {
            var client = V2(_ => throw new InvalidOperationException("down"));

            var (response, error) = await client.EchoV2Async(null!, new ifPOS.v2.EchoRequest { Message = "ping" });

            response.Should().BeNull();
            error.Should().Be("down");
        }
    }
}
