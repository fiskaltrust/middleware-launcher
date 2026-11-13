using fiskaltrust.ifPOS.v1.de;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Launcher.Middleware.LocalPosSystemApi;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.storage.serialization.V0;
using FluentAssertions;
using Moq;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    public class LocalPosSystemApiConfigurationTests
    {
        private static readonly Guid _cashBoxId = Guid.NewGuid();
        private static readonly Guid _queueId = Guid.NewGuid();

        private static LauncherConfiguration Launcher(bool sandbox = true) => new()
        {
            CashboxId = _cashBoxId,
            AccessToken = "token",
            Sandbox = sandbox,
            ServiceFolder = Path.Combine(Path.GetTempPath(), "ft"),
        };

        private static PackageConfiguration Helper(string[]? urls = null, Dictionary<string, object>? configuration = null) => new()
        {
            Id = Guid.NewGuid(),
            Package = MiddlewarePackages.LocalPosSystemApiHelper,
            Url = urls ?? ["rest://localhost:1500/possystem"],
            Configuration = configuration ?? new Dictionary<string, object>(),
        };

        private static ftCashBoxConfiguration CashBox(params PackageConfiguration[] helpers) => new()
        {
            ftCashBoxId = _cashBoxId,
            ftQueues = [new PackageConfiguration { Id = _queueId, Package = MiddlewarePackages.SQLiteQueue, Configuration = new Dictionary<string, object>() }],
            ftSignaturCreationDevices = [],
            helpers = helpers,
        };

        [Fact]
        public void FromConfiguration_Sandbox_ShouldDeriveDefaults()
        {
            var configuration = LocalPosSystemApiConfiguration.FromConfiguration(Launcher(sandbox: true), CashBox(Helper()));

            configuration.CashBoxId.Should().Be(_cashBoxId);
            configuration.AccessToken.Should().Be("token");
            configuration.LocalPosSystemApiHelperUrl.Should().Be(new Uri("http://localhost:1500/possystem"));
            configuration.PosSystemApiCloudUri.Should().Be(new Uri(LocalPosSystemApiConfiguration.PosSystemApiCloudUriSandbox));
            configuration.MessageBusUri.Should().Be(LocalPosSystemApiConfiguration.MessageBusUriSandbox);
            configuration.DatabasePath.Should().Be(Path.Combine(Path.GetTempPath(), "ft", "service", $"possystemapi-{_cashBoxId}-{_queueId}.sqlite"));
        }

        [Fact]
        public void FromConfiguration_Production_ShouldUseProductionEndpoints()
        {
            var configuration = LocalPosSystemApiConfiguration.FromConfiguration(Launcher(sandbox: false), CashBox(Helper()));

            configuration.PosSystemApiCloudUri.Should().Be(new Uri(LocalPosSystemApiConfiguration.PosSystemApiCloudUriProduction));
            configuration.MessageBusUri.Should().Be(LocalPosSystemApiConfiguration.MessageBusUriProduction);
        }

        [Fact]
        public void FromConfiguration_HelperConfigurationOverrides_ShouldTakePrecedenceCaseInsensitively()
        {
            var helper = Helper(configuration: new Dictionary<string, object>
            {
                ["localposSystemapihelperurl"] = "http://0.0.0.0:9999/api",
                ["POSSYSTEMAPICLOUDURI"] = "https://example.com",
                ["MessageBusUri"] = "bus.example.com/mqtt",
                ["DatabasePath"] = "/data/pos.sqlite",
            });

            var configuration = LocalPosSystemApiConfiguration.FromConfiguration(Launcher(), CashBox(helper));

            configuration.LocalPosSystemApiHelperUrl.Should().Be(new Uri("http://0.0.0.0:9999/api"));
            configuration.PosSystemApiCloudUri.Should().Be(new Uri("https://example.com"));
            configuration.MessageBusUri.Should().Be("bus.example.com/mqtt");
            configuration.DatabasePath.Should().Be("/data/pos.sqlite");
        }

        [Fact]
        public void FromConfiguration_NoHelper_ShouldThrow()
        {
            var act = () => LocalPosSystemApiConfiguration.FromConfiguration(Launcher(), CashBox());

            act.Should().Throw<InvalidOperationException>().WithMessage($"*no {MiddlewarePackages.LocalPosSystemApiHelper} helper*");
        }

        [Fact]
        public void FromConfiguration_MultipleHelpers_ShouldThrow()
        {
            var act = () => LocalPosSystemApiConfiguration.FromConfiguration(Launcher(), CashBox(Helper(), Helper()));

            act.Should().Throw<InvalidOperationException>().WithMessage("*Multiple*");
        }

        [Fact]
        public void FromConfiguration_NotExactlyOneQueue_ShouldThrow()
        {
            var cashBox = CashBox(Helper());
            cashBox.ftQueues = [];

            var act = () => LocalPosSystemApiConfiguration.FromConfiguration(Launcher(), cashBox);

            act.Should().Throw<InvalidOperationException>().WithMessage("*one queue*");
        }
    }

    public class InProcessScuRegistryTests
    {
        [Fact]
        public void TryGet_RegisteredUrl_ShouldReturnScu()
        {
            var registry = new InProcessScuRegistry();
            var scu = new Mock<IDESSCD>().Object;
            registry.Add(["grpc://localhost:1000", "rest://localhost:1001/scu"], scu);
            registry.Add(["grpc://localhost:2000"], new Mock<IDESSCD>().Object);

            registry.TryGet<IDESSCD>("grpc://localhost:1000", out var found).Should().BeTrue();
            found.Should().BeSameAs(scu);
        }

        [Fact]
        public void TryGet_UnknownUrlWithSingleScuOfType_ShouldFallBackToIt()
        {
            var registry = new InProcessScuRegistry();
            var scu = new Mock<IDESSCD>().Object;
            registry.Add(["grpc://localhost:1000"], scu);

            registry.TryGet<IDESSCD>("grpc://localhost:9999", out var found).Should().BeTrue();
            found.Should().BeSameAs(scu);
        }

        [Fact]
        public void TryGet_UnknownUrlWithMultipleScusOfType_ShouldNotGuess()
        {
            var registry = new InProcessScuRegistry();
            registry.Add(["grpc://localhost:1000"], new Mock<IDESSCD>().Object);
            registry.Add(["grpc://localhost:2000"], new Mock<IDESSCD>().Object);

            registry.TryGet<IDESSCD>("grpc://localhost:9999", out _).Should().BeFalse();
        }

        [Fact]
        public void TryGet_WrongType_ShouldNotMatch()
        {
            var registry = new InProcessScuRegistry();
            registry.Add(["grpc://localhost:1000"], new Mock<IDESSCD>().Object);

            registry.TryGet<fiskaltrust.ifPOS.v1.it.IITSSCD>("grpc://localhost:1000", out _).Should().BeFalse();
        }
    }

    public class InProcessScuClientFactoryTests
    {
        private static ClientConfiguration Config(string url) => new() { Url = url, UrlType = "grpc" };

        [Fact]
        public void CreateClient_RegisteredScu_ShouldReturnItWithoutUsingTheFallback()
        {
            var registry = new InProcessScuRegistry();
            var scu = new Mock<IDESSCD>().Object;
            registry.Add(["grpc://localhost:1000"], scu);
            var fallback = new Mock<IClientFactory<IDESSCD>>(MockBehavior.Strict);

            new InProcessScuClientFactory<IDESSCD>(registry, fallback.Object).CreateClient(Config("grpc://localhost:1000")).Should().BeSameAs(scu);
        }

        [Fact]
        public void CreateClient_NoRegisteredScu_ShouldUseTheFallbackAndWarn()
        {
            var fallbackClient = new Mock<IDESSCD>().Object;
            var fallback = new Mock<IClientFactory<IDESSCD>>();
            fallback.Setup(f => f.CreateClient(It.IsAny<ClientConfiguration>())).Returns(fallbackClient);
            var logger = new Mock<Microsoft.Extensions.Logging.ILogger>();
            logger.Setup(l => l.IsEnabled(It.IsAny<Microsoft.Extensions.Logging.LogLevel>())).Returns(true);

            var client = new InProcessScuClientFactory<IDESSCD>(new InProcessScuRegistry(), fallback.Object, logger.Object).CreateClient(Config("net.tcp://localhost:1/scu"));

            client.Should().BeSameAs(fallbackClient);
            logger.Verify(l => l.Log(
                Microsoft.Extensions.Logging.LogLevel.Warning,
                It.IsAny<Microsoft.Extensions.Logging.EventId>(),
                It.Is<It.IsAnyType>((state, _) => state.ToString()!.Contains("net.tcp://localhost:1/scu")),
                It.IsAny<Exception?>(),
                It.IsAny<Func<It.IsAnyType, Exception?, string>>()), Times.Once);
        }
    }

    public class MiddlewarePackagesTests
    {
        [Fact]
        public void CreateScuBootstrapper_UnknownPackage_ShouldThrowNotSupported()
        {
            var act = () => MiddlewarePackages.CreateScuBootstrapper("fiskaltrust.Middleware.SCU.Unknown");

            act.Should().Throw<NotSupportedException>();
        }

        [Fact]
        public void CreateQueueBootstrapper_UnknownPackage_ShouldThrowNotSupported()
        {
            var act = () => MiddlewarePackages.CreateQueueBootstrapper("fiskaltrust.Middleware.Queue.Unknown");

            act.Should().Throw<NotSupportedException>();
        }

        [Fact]
        public void CreateScuBootstrapper_AllSupportedScus_ShouldCreateBootstrapper()
        {
            foreach (var package in MiddlewarePackages.SupportedScus)
            {
                MiddlewarePackages.CreateScuBootstrapper(package).Should().NotBeNull(package);
            }
        }
    }
}
