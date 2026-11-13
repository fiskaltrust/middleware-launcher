using fiskaltrust.Launcher.Extensions;
using Microsoft.Extensions.Hosting;
using Moq;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    internal class StubLifetime : ILifetime
    {
        public IHostApplicationLifetime ApplicationLifetime { get; init; } = Mock.Of<IHostApplicationLifetime>(l => l.ApplicationStopping == CancellationToken.None);

        public int StartupCompletedCount { get; private set; }

        public void ServiceStartupCompleted() => StartupCompletedCount++;

        public Task WaitForStartAsync(CancellationToken cancellationToken) => Task.CompletedTask;

        public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }
}
