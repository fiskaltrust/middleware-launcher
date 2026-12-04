using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    /// <summary>
    /// The host stops every hosted service exactly once when it is waited for (the final upload of the Helipad uploader runs in its stop),
    /// so a caller that starts and waits for the host must not stop it again. These tests pin that behaviour, and that the host does not
    /// stop the services that were started when a later one fails to start (the same is true for the other launcher commands).
    /// </summary>
    public class HostShutdownTests
    {
        private class CountingHostedService : IHostedService
        {
            private readonly Exception? _startFailure;

            public CountingHostedService(Exception? startFailure = null)
            {
                _startFailure = startFailure;
            }

            public int StartCount { get; private set; }
            public int StopCount { get; private set; }

            public Task StartAsync(CancellationToken cancellationToken)
            {
                StartCount++;
                return _startFailure is null ? Task.CompletedTask : Task.FromException(_startFailure);
            }

            public Task StopAsync(CancellationToken cancellationToken)
            {
                StopCount++;
                return Task.CompletedTask;
            }
        }

        private static IHost Build(params IHostedService[] services)
            => new HostBuilder()
                .ConfigureServices(s =>
                {
                    foreach (var service in services)
                    {
                        s.AddSingleton(service);
                    }
                })
                .Build();

        [Fact]
        public async Task WaitForShutdownAsync_ShutdownRequested_ShouldStopEachServiceOnce()
        {
            var service = new CountingHostedService();
            using var host = Build(service);
            using var shutdown = new CancellationTokenSource();

            await host.StartAsync(shutdown.Token);
            shutdown.Cancel();
            await host.WaitForShutdownAsync(shutdown.Token);

            service.StartCount.Should().Be(1);
            service.StopCount.Should().Be(1);
        }

        [Fact]
        public async Task StartAsync_ApplicationStarted_ShouldBeRaisedAfterAllServicesStarted()
        {
            var first = new CountingHostedService();
            var second = new CountingHostedService();
            using var host = Build(first, second);
            var startedServicesWhenRaised = -1;
            host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted.Register(() => startedServicesWhenRaised = first.StartCount + second.StartCount);

            await host.StartAsync();

            startedServicesWhenRaised.Should().Be(2);
        }

        [Fact]
        public async Task StartAsync_ServiceFailsToStart_ShouldThrowAndNotStartTheLaterServices()
        {
            var failing = new CountingHostedService(new NotSupportedException("cannot start"));
            var after = new CountingHostedService();
            using var host = Build(failing, after);
            var started = false;
            host.Services.GetRequiredService<IHostApplicationLifetime>().ApplicationStarted.Register(() => started = true);

            var act = () => host.StartAsync();

            await act.Should().ThrowAsync<NotSupportedException>();
            started.Should().BeFalse();
            after.StartCount.Should().Be(0);
        }

        [Fact]
        public async Task StartAsync_ServiceFailsToStart_ShouldLeaveTheStartedServicesRunningUntilTheHostIsStopped()
        {
            var before = new CountingHostedService();
            var failing = new CountingHostedService(new NotSupportedException("cannot start"));
            using var host = Build(before, failing);

            await FluentActions.Awaiting(() => host.StartAsync()).Should().ThrowAsync<NotSupportedException>();
            before.StopCount.Should().Be(0);

            await host.StopAsync();
            before.StopCount.Should().Be(1);
        }
    }
}
