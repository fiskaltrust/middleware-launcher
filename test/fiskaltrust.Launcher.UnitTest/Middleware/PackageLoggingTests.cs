using fiskaltrust.ifPOS.v1;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Launcher.Middleware.Helipad;
using fiskaltrust.Launcher.Middleware.LocalPosSystemApi;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.storage.serialization.V0;
using FluentAssertions;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Moq;
using Serilog;
using Serilog.Core;
using Serilog.Events;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    /// <summary>
    /// The monolithic launcher hosts all packages in one process, so the log lines of a package are labelled with its name through the
    /// <c>EnrichedPackage</c> property, which is what the output template of the launcher prints (the run command gets it from the process hosts).
    /// </summary>
    public class CollectingSink : ILogEventSink
    {
        public List<LogEvent> Events { get; } = new();

        public void Emit(LogEvent logEvent)
        {
            lock (Events)
            {
                Events.Add(logEvent);
            }
        }

        public Serilog.ILogger CreateLogger() => new LoggerConfiguration().MinimumLevel.Verbose().WriteTo.Sink(this).CreateLogger();

        public string? PackageOf(string message)
        {
            lock (Events)
            {
                var logEvent = Events.Single(e => e.RenderMessage() == message);
                return logEvent.Properties.TryGetValue("EnrichedPackage", out var value) ? ((ScalarValue)value).Value as string : null;
            }
        }

        public bool HasMessageStartingWith(string prefix)
        {
            lock (Events)
            {
                return Events.Any(e => e.RenderMessage().StartsWith(prefix));
            }
        }

        public string? PackageOfMessageStartingWith(string prefix)
        {
            lock (Events)
            {
                var logEvent = Events.Single(e => e.RenderMessage().StartsWith(prefix));
                return logEvent.Properties.TryGetValue("EnrichedPackage", out var value) ? ((ScalarValue)value).Value as string : null;
            }
        }
    }

    /// <summary>These tests replace the global logger, which the packages log through, so they must not run in parallel with each other.</summary>
    [CollectionDefinition(nameof(GlobalLoggerCollection), DisableParallelization = true)]
    public class GlobalLoggerCollection { }

    public abstract class GlobalLoggerTestBase : IDisposable
    {
        private readonly Serilog.ILogger _previous = Log.Logger;

        protected CollectingSink Sink { get; } = new();

        protected GlobalLoggerTestBase()
        {
            Log.Logger = Sink.CreateLogger();
        }

        public void Dispose() => Log.Logger = _previous;
    }

    [Collection(nameof(GlobalLoggerCollection))]
    public class PackageLoggingTests : GlobalLoggerTestBase
    {
        [Fact]
        public void CreateFactory_ShouldLabelEventsWithThePackage()
        {
            using var factory = PackageLogging.CreateFactory("fiskaltrust.Middleware.Queue.SQLite");

            factory.CreateLogger("Some.Category").LogInformation("hello");

            // The output template prints the property right after the level, so it carries the separating space (like the run command does).
            Sink.PackageOf("hello").Should().Be(" fiskaltrust.Middleware.Queue.SQLite");
        }

        [Fact]
        public async Task CreateFactory_ShouldKeepTheLabelOnOtherThreads()
        {
            using var factory = PackageLogging.CreateFactory("fiskaltrust.Middleware.SCU.DE.Swissbit");
            var logger = factory.CreateLogger<PackageLoggingTests>();

            await Task.Run(() => logger.LogWarning("later"));

            Sink.PackageOf("later").Should().Be(" fiskaltrust.Middleware.SCU.DE.Swissbit");
        }

        [Fact]
        public void CreateFactory_DifferentPackages_ShouldNotLeakIntoEachOther()
        {
            using var first = PackageLogging.CreateFactory("first");
            using var second = PackageLogging.CreateFactory("second");

            first.CreateLogger("a").LogInformation("from first");
            second.CreateLogger("b").LogInformation("from second");

            Sink.PackageOf("from first").Should().Be(" first");
            Sink.PackageOf("from second").Should().Be(" second");
        }

        [Fact]
        public void CreateFactory_ShouldNotCloseTheGlobalLogger()
        {
            PackageLogging.CreateFactory("first").Dispose();
            Log.Information("still open");

            Sink.Events.Should().ContainSingle(e => e.RenderMessage() == "still open");
        }
    }

    public class MiddlewarePackageNamesTests
    {

        [Fact]
        public void HelipadHelper_ShouldBeTheHelipadPackageName()
        {
            MiddlewareProvider.HelipadHelper.Should().Be("fiskaltrust.Middleware.Helper.Helipad");
        }
    }

    [Collection(nameof(GlobalLoggerCollection))]
    public class PackageLoggingWiringTests : GlobalLoggerTestBase
    {
        private static readonly Guid _cashBoxId = Guid.NewGuid();
        private static readonly Guid _queueId = Guid.NewGuid();

        private static LauncherConfiguration Launcher() => new()
        {
            CashboxId = _cashBoxId,
            AccessToken = "token",
            Sandbox = true,
            UseOffline = true,
            ServiceFolder = Path.Combine(Path.GetTempPath(), "ft-" + Guid.NewGuid()),
        };

        private static ftCashBoxConfiguration CashBox() => new()
        {
            ftCashBoxId = _cashBoxId,
            ftQueues = [new PackageConfiguration { Id = _queueId, Package = MiddlewareProvider.SQLiteQueue, Configuration = new Dictionary<string, object>() }],
            ftSignaturCreationDevices = [],
            helpers = [],
        };

        private class LoggingBootstrapper : IMiddlewareBootstrapper
        {
            public Guid Id { get; set; }
            public Dictionary<string, object> Configuration { get; set; } = new();

            public void ConfigureServices(IServiceCollection services)
                => services.AddSingleton<Marker>(sp =>
                {
                    sp.GetRequiredService<ILogger<Marker>>().LogInformation("from the package");
                    sp.GetRequiredService<ILoggerFactory>().CreateLogger("other").LogInformation("from the factory");
                    return new Marker();
                });
        }

        private class Marker { }

        [Fact]
        public void Bootstrap_ShouldLabelTheLogsOfThePackage()
        {
            var launcher = Launcher();
            var cashBox = CashBox();
            var provider = new PackageServiceProviderFactory(launcher, cashBox.Serialize());

            var services = provider.Create(
                new LoggingBootstrapper(),
                new PackageConfiguration { Id = Guid.NewGuid(), Package = "fiskaltrust.Middleware.SCU.DE.Swissbit", Configuration = new Dictionary<string, object>() },
                "fiskaltrust.Middleware.SCU.DE.Swissbit");
            services.GetRequiredService<Marker>();

            Sink.PackageOf("from the package").Should().Be(" fiskaltrust.Middleware.SCU.DE.Swissbit");
            Sink.PackageOf("from the factory").Should().Be(" fiskaltrust.Middleware.SCU.DE.Swissbit");
        }

        [Fact]
        public void PosSystemApiLabel_ShouldLabelTheEventsOfTheApiByTheirCategory()
        {
            var logger = new LoggerConfiguration()
                .MinimumLevel.Verbose()
                .MinimumLevel.Override("Microsoft", LogEventLevel.Warning)
                .Enrich.With<PosSystemApiLabelEnricher>()
                .WriteTo.Sink(Sink)
                .CreateLogger();
            using var factory = new Serilog.Extensions.Logging.SerilogLoggerFactory(logger);

            factory.CreateLogger("fiskaltrust.Api.PosSystem.Core.PosSystemApiCore").LogInformation("from the core");
            factory.CreateLogger(typeof(LocalPosSystemApiExtensions)).LogInformation("from the launcher");
            factory.CreateLogger("fiskaltrust.Launcher.Middleware.MiddlewareProvider").LogInformation("from the middleware");
            factory.CreateLogger("Microsoft.Hosting.Lifetime").LogInformation("from the host");
            factory.CreateLogger("Microsoft.Hosting.Lifetime").LogWarning("warning from the host");

            Sink.PackageOf("from the core").Should().Be(" fiskaltrust.Api.PosSystem");
            Sink.PackageOf("from the launcher").Should().Be(" fiskaltrust.Api.PosSystem");
            Sink.PackageOf("from the middleware").Should().BeNull();
            Sink.HasMessageStartingWith("from the host").Should().BeFalse("the level overrides of the launcher still apply");
            Sink.PackageOf("warning from the host").Should().BeNull();
        }

        private const string StartMessage = "Uploading the journals of the queue to Helipad every";

        [Fact]
        public async Task HelipadUploader_ShouldLabelItsLogs()
        {
            var launcher = Launcher();
            launcher.UseOffline = false;
            launcher.HelipadUrl = new Uri("https://helipad.example.com");
            var cashBox = CashBox();

            var services = new ServiceCollection();
            services.AddSingleton(Mock.Of<IMiddlewareClientProvider>());
            services.AddHelipadUploader(launcher, cashBox).Should().BeTrue();
            using var provider = services.BuildServiceProvider();

            // The uploader logs when it starts its periodic upload; cancelling the token passed to StartAsync ends it before the first interval elapsed.
            var uploader = provider.GetRequiredService<HelipadUploader>();
            using var cts = new CancellationTokenSource();
            await uploader.StartAsync(cts.Token);
            SpinWait.SpinUntil(() => Sink.HasMessageStartingWith(StartMessage), TimeSpan.FromSeconds(10)).Should().BeTrue();
            cts.Cancel();
            try
            {
                await uploader.ExecuteTask!;
            }
            catch (OperationCanceledException)
            {
            }

            Sink.PackageOfMessageStartingWith(StartMessage).Should().Be(" fiskaltrust.Middleware.Helper.Helipad");
        }
    }
}
