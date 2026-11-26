using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Launcher.Middleware.LocalPosSystemApi;
using fiskaltrust.storage.serialization.V0;
using FluentAssertions;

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
