using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Launcher.Middleware.LocalPosSystemApi;
using fiskaltrust.storage.serialization.V0;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Moq;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    /// <summary>The local PosSystem API is served by the web server of the application, configured by <c>AddLocalPosSystemApi</c> and <c>UseLocalPosSystemApi</c>.</summary>
    [Collection(nameof(GlobalLoggerCollection))]
    public class LocalPosSystemApiHostTests
    {
        private static readonly Guid _cashBoxId = Guid.NewGuid();

        private static int GetFreePort()
        {
            var listener = new System.Net.Sockets.TcpListener(System.Net.IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                return ((System.Net.IPEndPoint)listener.LocalEndpoint).Port;
            }
            finally
            {
                listener.Stop();
            }
        }

        private static (WebApplication App, Mock<IMiddlewareClientProvider> ClientProvider, Mock<IMiddlewareClient> Client, int Port) Build(int? cloudPort = null)
        {
            var port = GetFreePort();
            var launcher = new LauncherConfiguration
            {
                CashboxId = _cashBoxId,
                AccessToken = "token",
                Sandbox = true,
                UseOffline = true,
                ServiceFolder = Path.Combine(Path.GetTempPath(), "ft-" + Guid.NewGuid()),
            };
            var cashBox = new ftCashBoxConfiguration
            {
                ftCashBoxId = _cashBoxId,
                ftQueues = [new PackageConfiguration { Id = Guid.NewGuid(), Package = MiddlewareProvider.SQLiteQueue, Configuration = new Dictionary<string, object>() }],
                ftSignaturCreationDevices = [],
                helpers = [new PackageConfiguration { Id = Guid.NewGuid(), Package = MiddlewareProvider.LocalPosSystemApiHelper, Url = [$"rest://localhost:{port}/possystem"], Configuration = cloudPort is null ? new Dictionary<string, object>() : new Dictionary<string, object> { ["PosSystemApiCloudUri"] = $"http://localhost:{cloudPort}" } }],
            };
            var client = new Mock<IMiddlewareClient>();
            var clientProvider = new Mock<IMiddlewareClientProvider>();
            clientProvider.Setup(p => p.Client).Returns(client.Object);

            var builder = WebApplication.CreateBuilder();
            builder.Services.AddSingleton(launcher);
            builder.Services.AddSingleton(cashBox);
            builder.Services.AddSingleton(new PackageServiceProviderFactory(launcher, cashBox.Serialize()));
            builder.Services.AddSingleton(clientProvider.Object);
            builder.Services.AddLocalPosSystemApi();

            var app = builder.Build();
            app.UseLocalPosSystemApi();
            return (app, clientProvider, client, port);
        }

        [Fact]
        public async Task Start_ShouldServeTheApiOnTheAddressOfTheHelper()
        {
            var (app, _, _, port) = Build();
            await using var _ = app;
            await app.StartAsync();

            using var http = new HttpClient();
            var response = await http.GetAsync($"http://localhost:{port}/possystem/version");

            response.IsSuccessStatusCode.Should().BeTrue();
            (await response.Content.ReadAsStringAsync()).Should().Contain("api:v2");
            await app.StopAsync();
        }

        [Fact]
        public async Task Start_ShouldNotReadTheClientOfTheQueueBeforeItIsNeeded()
        {
            // The host constructs everything before the queue is started, so the client must only be read when it is first resolved.
            var (app, clientProvider, client, _) = Build();
            await using var _ = app;
            await app.StartAsync();

            clientProvider.Verify(p => p.Client, Times.Never);
            app.Services.GetRequiredService<IMiddlewareClient>().Should().BeSameAs(client.Object);
            await app.StopAsync();
        }

        [Theory]
        [InlineData("v2/issue/abc")]
        [InlineData("v2/cart")]
        [InlineData("v2/order/x/y")]
        [InlineData("v2/issueRequest")]
        [InlineData("v2/cartResponse")]
        [InlineData("v2/PeekorderRequestState")]
        public async Task Request_ServedByTheCloud_ShouldBeForwardedWithoutThePathBase(string path)
        {
            var cloudPort = GetFreePort();
            var cloudBuilder = WebApplication.CreateBuilder();
            cloudBuilder.WebHost.UseUrls($"http://localhost:{cloudPort}");
            await using var cloud = cloudBuilder.Build();
            cloud.Run(context => context.Response.WriteAsync($"cloud:{context.Request.Method}:{context.Request.Path}"));
            await cloud.StartAsync();

            var (app, _, _, port) = Build(cloudPort);
            await using var _ = app;
            await app.StartAsync();

            using var http = new HttpClient();
            var response = await http.GetAsync($"http://localhost:{port}/possystem/{path}");

            (await response.Content.ReadAsStringAsync()).Should().Be($"cloud:GET:/{path}");
            await app.StopAsync();
            await cloud.StopAsync();
        }

        [Theory]
        [InlineData("POST", "v2/echo")]
        [InlineData("POST", "v2/sign")]
        [InlineData("POST", "v2/pay")]
        [InlineData("POST", "v2/signRequest")]
        [InlineData("POST", "v2/payResponse")]
        [InlineData("GET", "v2/PeekechoRequestState")]
        [InlineData("POST", "v2/journal")]
        [InlineData("GET", "v2/journal/OperationItem/6f3d2c1e-0000-0000-0000-000000000001")]
        [InlineData("GET", "v2/PeekJournalItem/6f3d2c1e-0000-0000-0000-000000000001/OperationItem")]
        [InlineData("GET", "v2/PeekJournalItem/6f3d2c1e-0000-0000-0000-000000000001/OperationItem/6f3d2c1e-0000-0000-0000-000000000002")]
        public async Task Request_ServedByTheCore_ShouldBeRoutedToTheCoreWhichRejectsMissingCashboxHeaders(string method, string path)
        {
            var (app, _, _, port) = Build();
            await using var _ = app;
            await app.StartAsync();

            using var http = new HttpClient();
            var response = await http.SendAsync(new HttpRequestMessage(new HttpMethod(method), $"http://localhost:{port}/possystem/{path}"));

            response.StatusCode.Should().Be(System.Net.HttpStatusCode.BadRequest);
            await app.StopAsync();
        }
    }
}
