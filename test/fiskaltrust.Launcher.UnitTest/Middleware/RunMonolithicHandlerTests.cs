using System.Security.Cryptography;
using fiskaltrust.Launcher.Commands;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Launcher.Helpers;
using fiskaltrust.storage.serialization.V0;
using FluentAssertions;


namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    [Collection(nameof(GlobalLoggerCollection))]
    public class RunMonolithicHandlerTests : GlobalLoggerTestBase
    {

        [Fact]
        public async Task HandleAsync_MiddlewareCannotBeStarted_ShouldReturnOneAndNotReportTheStartupAsCompleted()
        {
            var cashBoxId = Guid.NewGuid();
            var launcher = new LauncherConfiguration
            {
                CashboxId = cashBoxId,
                AccessToken = "token",
                Sandbox = true,
                UseOffline = true,
                ServiceFolder = Path.Combine(Path.GetTempPath(), "ft-" + Guid.NewGuid()),
            };
            // The package of the queue is not supported, so the middleware cannot be started.
            var cashBox = new ftCashBoxConfiguration
            {
                ftCashBoxId = cashBoxId,
                ftQueues = [new PackageConfiguration { Id = Guid.NewGuid(), Package = "fiskaltrust.Middleware.Queue.Unknown", Configuration = new Dictionary<string, object>() }],
                ftSignaturCreationDevices = [],
                helpers = [],
            };
            var lifetime = new StubLifetime();
            using var ecdh = ECDiffieHellman.Create();

            var exitCode = await RunMonolithicHandler.HandleAsync(
                new CommonOptions(launcher, "launcher.json", "legacy.json"),
                new CommonProperties(launcher, cashBox, ecdh, null!),
                new RunMonolithicOptions(),
                new RunServices(lifetime, new SelfUpdater(new LauncherProcessId(0), new LauncherExecutablePath { Path = "launcher" }), new LauncherExecutablePath { Path = "launcher" }));

            exitCode.Should().Be(1);
            lifetime.StartupCompletedCount.Should().Be(0);
        }
    }
}
