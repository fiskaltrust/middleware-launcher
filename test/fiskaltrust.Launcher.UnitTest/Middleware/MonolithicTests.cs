using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Launcher.Middleware.LocalPosSystemApi;
using fiskaltrust.storage.serialization.V0;
using FluentAssertions;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using Moq;
using fiskaltrust.Api.PosSystem.Core.Models;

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
        public void Options_Sandbox_ShouldDeriveDefaults()
        {
            var helper = Helper();

            var options = Local(CashBox(helper), helper, sandbox: true);

            options.CashBoxId.Should().Be(_cashBoxId);
            options.AccessToken.Should().Be("token");
            options.Configuration.Should().Contain(_cashBoxId.ToString());
            options.Sandbox.Should().BeTrue();
            options.LocalPosSystemApiHelperUrl.Should().Be("http://localhost:1500/possystem");
            options.PosSystemApiCloudUri.Should().Be(new Uri(PosSystemApiCoreLocalConfigureOptions.PosSystemApiCloudUriSandbox));
            options.MessageBusUri.Should().Be(PosSystemApiCoreLocalConfigureOptions.MessageBusUriSandbox);
            options.DatabasePath.Should().Be(Path.Combine(Path.GetTempPath(), "ft", "service", $"possystemapi-{_cashBoxId}-{_queueId}.sqlite"));
        }

        [Fact]
        public void Options_Production_ShouldUseProductionEndpoints()
        {
            var helper = Helper();

            var options = Local(CashBox(helper), helper, sandbox: false);

            options.Sandbox.Should().BeFalse();
            options.PosSystemApiCloudUri.Should().Be(new Uri(PosSystemApiCoreLocalConfigureOptions.PosSystemApiCloudUriProduction));
            options.MessageBusUri.Should().Be(PosSystemApiCoreLocalConfigureOptions.MessageBusUriProduction);
        }

        [Fact]
        public void CoreOptions_ShouldBeFilledFromTheLocalOptions()
        {
            var helper = Helper();

            var core = Provider(CashBox(helper), helper, sandbox: false).GetRequiredService<IOptions<PosSystemApiCoreOptions>>().Value;

            core.Sandbox.Should().BeFalse();
            core.LauncherEnvironment.Should().Be(LauncherEnvironments.Local);
            core.MessageBusUri.Should().Be(PosSystemApiCoreLocalConfigureOptions.MessageBusUriProduction);
        }

        [Fact]
        public void Options_HelperConfigurationOverrides_ShouldTakePrecedenceCaseInsensitively()
        {
            var helper = Helper(configuration: new Dictionary<string, object>
            {
                ["localposSystemapihelperurl"] = "http://0.0.0.0:9999/api",
                ["POSSYSTEMAPICLOUDURI"] = "https://example.com",
                ["MessageBusUri"] = "bus.example.com/mqtt",
                ["DatabasePath"] = "/data/pos.sqlite",
            });

            var provider = Provider(CashBox(helper), helper);
            var options = provider.GetRequiredService<IOptions<PosSystemApiCoreLocalOptions>>().Value;

            options.LocalPosSystemApiHelperUrl.Should().Be("http://0.0.0.0:9999/api");
            options.PosSystemApiCloudUri.Should().Be(new Uri("https://example.com"));
            options.MessageBusUri.Should().Be("bus.example.com/mqtt");
            options.DatabasePath.Should().Be("/data/pos.sqlite");
            provider.GetRequiredService<IOptions<PosSystemApiCoreOptions>>().Value.MessageBusUri.Should().Be("bus.example.com/mqtt");
        }

        [Fact]
        public async Task Start_NoHelper_ShouldThrow()
        {
            var act = () => StartProvider(CashBox());

            (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage($"*no {MiddlewarePackages.LocalPosSystemApiHelper} helper*");
        }

        [Fact]
        public async Task Start_MultipleHelpers_ShouldThrow()
        {
            var act = () => StartProvider(CashBox(Helper(), Helper()));

            (await act.Should().ThrowAsync<InvalidOperationException>()).WithMessage("*Multiple*");
        }

        [Fact]
        public void Options_NotExactlyOneQueue_ShouldThrow()
        {
            var helper = Helper();
            var cashBox = CashBox(helper);
            cashBox.ftQueues = [];

            var act = () => Local(cashBox, helper);

            act.Should().Throw<InvalidOperationException>().WithMessage("*one queue*");
        }

        [Fact]
        public void Options_HelperWithoutUrl_ShouldThrow()
        {
            var helper = Helper(urls: []);

            var act = () => Local(CashBox(helper), helper);

            act.Should().Throw<InvalidOperationException>().WithMessage("*no url configured*");
        }

        private static ServiceProvider Provider(ftCashBoxConfiguration cashBox, PackageConfiguration helper, bool sandbox = true)
        {
            var factory = new PackageServiceProviderFactory(Launcher(sandbox), cashBox.Serialize());
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(factory.ProcessConfiguration(helper).Select(entry => new KeyValuePair<string, string?>(entry.Key, entry.Value?.ToString())))
                .Build();

            return new ServiceCollection()
                .AddSingleton<IConfiguration>(configuration)
                .AddLocalPosSystemApiOptions(helper.Id)
                .BuildServiceProvider();
        }

        private static PosSystemApiCoreLocalOptions Local(ftCashBoxConfiguration cashBox, PackageConfiguration helper, bool sandbox = true) =>
            Provider(cashBox, helper, sandbox).GetRequiredService<IOptions<PosSystemApiCoreLocalOptions>>().Value;

        private static Task StartProvider(ftCashBoxConfiguration cashBox) =>
            new PosSystemApiProvider(cashBox, new PackageServiceProviderFactory(Launcher(), cashBox.Serialize()), Mock.Of<IMiddlewareClientProvider>()).StartAsync(CancellationToken.None);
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
