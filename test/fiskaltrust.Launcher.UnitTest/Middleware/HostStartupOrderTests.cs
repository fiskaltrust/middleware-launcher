using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Launcher.Middleware.Helipad;
using fiskaltrust.Launcher.Middleware.LocalPosSystemApi;
using fiskaltrust.storage.serialization.V0;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Moq;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    /// <summary>
    /// The monolithic launcher lets the host order the startup: the packages and the Helipad uploader are hosted services that are registered in this order,
    /// and the web server serving the PosSystem API starts last. These tests use the registration of the launcher with a cashbox that cannot be started.
    /// </summary>
    [Collection(nameof(GlobalLoggerCollection))]
    public class HostStartupOrderTests
    {
        private class RecordingHostedService : IHostedService
        {
            public bool Started { get; private set; }

            public Task StartAsync(CancellationToken cancellationToken)
            {
                Started = true;
                return Task.CompletedTask;
            }

            public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
        }

        private static readonly Guid _cashBoxId = Guid.NewGuid();

        private static LauncherConfiguration Launcher() => new()
        {
            CashboxId = _cashBoxId,
            AccessToken = "token",
            Sandbox = true,
            UseOffline = false,
            HelipadUrl = new Uri("https://helipad.example.com"),
            ServiceFolder = Path.Combine(Path.GetTempPath(), "ft-" + Guid.NewGuid()),
        };

        // The package of the queue is not supported, so the middleware cannot be started.
        private static ftCashBoxConfiguration UnstartableCashBox() => new()
        {
            ftCashBoxId = _cashBoxId,
            ftQueues = [new PackageConfiguration { Id = Guid.NewGuid(), Package = "fiskaltrust.Middleware.Queue.Unknown", Configuration = new Dictionary<string, object>() }],
            ftSignaturCreationDevices = [],
            helpers = [new PackageConfiguration { Id = Guid.NewGuid(), Package = MiddlewareProvider.LocalPosSystemApiHelper, Url = ["rest://localhost:1500/possystem"], Configuration = new Dictionary<string, object>() }],
        };

        private static (IHost Host, RecordingHostedService After) Build()
        {
            var launcher = Launcher();
            var cashBox = UnstartableCashBox();
            var after = new RecordingHostedService();

            var builder = WebApplication.CreateBuilder();
            builder.Services.AddSingleton(launcher);
            builder.Services.AddSingleton(cashBox);

            builder.Services.AddMiddlewareProvider();
            builder.Services.AddHelipadUploader(launcher, cashBox);
            builder.Services.AddLocalPosSystemApi();
            builder.Services.AddHostedService(_ => after);

            var host = builder.Build();
            host.UseLocalPosSystemApi();

            return (host, after);
        }

        [Fact]
        public async Task StartAsync_MiddlewareCannotBeStarted_ShouldFailTheStartAndNotStartTheLaterServices()
        {
            var (host, after) = Build();
            using var _ = host;

            var act = () => host.StartAsync();

            await act.Should().ThrowAsync<NotSupportedException>();
            after.Started.Should().BeFalse();
        }

        [Fact]
        public async Task StartAsync_MiddlewareCannotBeStarted_ShouldNotLeaveTheUploaderOrTheApiRunning()
        {
            var (host, _) = Build();
            using var _ = host;

            await FluentActions.Awaiting(() => host.StartAsync()).Should().ThrowAsync<NotSupportedException>();

            host.Services.GetRequiredService<HelipadUploader>().ExecuteTask.Should().BeNull();
        }

        [Fact]
        public void Services_ShouldBeConstructableBeforeTheMiddlewareIsStarted()
        {
            // The host constructs all hosted services before it starts the first one, so none of them may need the client in its constructor.
            var (host, _) = Build();
            using var _ = host;

            var hostedServices = host.Services.GetServices<IHostedService>().ToList();

            hostedServices.Select(s => s.GetType()).Should().ContainInOrder(typeof(ScuProvider), typeof(MiddlewareProvider), typeof(HelipadUploader), typeof(RecordingHostedService));
            // The web server serving the PosSystem API is the last one, so it starts after everything it needs.
            hostedServices.Last().GetType().Name.Should().Be("GenericWebHostService");
        }

        [Fact]
        public void Client_BeforeTheMiddlewareIsStarted_ShouldThrow()
        {
            var (host, _) = Build();
            using var _ = host;

            var provider = host.Services.GetRequiredService<IMiddlewareClientProvider>();

            var act = () => provider.Client;

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public void ClientProvider_ShouldBeTheMiddlewareProviderTheHostStarts()
        {
            var (host, _) = Build();
            using var _ = host;

            host.Services.GetRequiredService<IMiddlewareClientProvider>().Should().BeSameAs(host.Services.GetRequiredService<MiddlewareProvider>());
        }
    }
}
