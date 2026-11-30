using fiskaltrust.ifPOS.v1.at;
using fiskaltrust.ifPOS.v1.it;
using fiskaltrust.ifPOS.v2.be;
using fiskaltrust.ifPOS.v2.es;
using fiskaltrust.ifPOS.v2.pl;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Middleware;
using fiskaltrust.Launcher.Middleware.Signing;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.storage.serialization.V0;
using FluentAssertions;
using Microsoft.Extensions.Logging.Abstractions;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    /// <summary>
    /// SCUs that are hosted by a signing service are never started, the provider creates their client when it is requested.
    /// The SCUs that are started are IT SCUs of the CustomRTServer package, which does not connect on start.
    /// </summary>
    public class ScuProviderTests
    {
        private const string SigningIt = "https://signing.fiskaltrust.it";
        private const string SigningSandboxIt = "https://signing-sandbox.fiskaltrust.it";

        private static readonly Guid _cashBoxId = Guid.NewGuid();

        private static ClientConfiguration Config(string url) => new() { Url = url, UrlType = "grpc" };

        private static PackageConfiguration Scu(Guid id, string package, params string[] urls) => new()
        {
            Id = id,
            Package = package,
            Url = urls,
            Configuration = new Dictionary<string, object> { ["ServerUrl"] = "http://localhost:1" },
        };

        private static PackageConfiguration PackageScu(Guid id, params string[] urls) => Scu(id, "fiskaltrust.Middleware.SCU.IT.CustomRTServer", urls);

        private static async Task<ScuProvider> StartedAsync(params PackageConfiguration[] scus)
        {
            var launcher = new LauncherConfiguration { CashboxId = _cashBoxId, AccessToken = "token", ServiceFolder = Path.Combine(Path.GetTempPath(), "ft-" + Guid.NewGuid()) };
            var cashBox = new ftCashBoxConfiguration { ftCashBoxId = _cashBoxId, ftQueues = [], ftSignaturCreationDevices = scus, helpers = [] };
            var provider = new ScuProvider(NullLogger<ScuProvider>.Instance, launcher, cashBox, new PackageServiceProviderFactory(launcher, "{}"));
            await provider.StartAsync(CancellationToken.None);
            return provider;
        }

        private static IITSSCD CreateClient(ScuProvider provider, string url) => ((IClientFactory<IITSSCD>)provider).CreateClient(Config(url));

        [Fact]
        public async Task StartAsync_SigningUrl_ShouldNotStartTheScu()
        {
            // The package does not exist, so starting it would throw.
            var provider = await StartedAsync(Scu(Guid.NewGuid(), "fiskaltrust.Middleware.SCU.Unknown", SigningIt));

            var act = () => provider.GetById<IITSSCD>(null);

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public async Task StartAsync_ScuOfNoSupportedPackage_ShouldThrowNotSupported()
        {
            var act = () => StartedAsync(Scu(Guid.NewGuid(), "fiskaltrust.Middleware.SCU.Unknown", "grpc://localhost:1000"));

            await act.Should().ThrowAsync<NotSupportedException>();
        }

        [Fact]
        public async Task CreateClient_SigningUrlWithoutScus_ShouldCreateTheSigningClient()
        {
            var provider = await StartedAsync();

            CreateClient(provider, SigningIt).Should().BeOfType<SigningITITSSCD>();
            ((IClientFactory<IATSSCD>)provider).CreateClient(Config("https://signing.fiskaltrust.at")).Should().BeOfType<SigningATSSCD>();
        }

        [Fact]
        public async Task CreateClient_SigningUrlOfAnotherMarket_ShouldThrowNotSupported()
        {
            var provider = await StartedAsync();

            var act = () => CreateClient(provider, "https://signing.fiskaltrust.at");

            act.Should().Throw<NotSupportedException>();
        }

        [Fact]
        public async Task CreateClient_SigningUrlWithStartedScu_ShouldStillCreateTheSigningClient()
        {
            var provider = await StartedAsync(PackageScu(Guid.NewGuid(), "grpc://localhost:1000"));

            CreateClient(provider, SigningIt).Should().BeOfType<SigningITITSSCD>();
        }

        [Fact]
        public async Task CreateClient_RegisteredUrl_ShouldReturnStartedScu()
        {
            var id = Guid.NewGuid();
            var provider = await StartedAsync(PackageScu(id, "grpc://localhost:1000", "rest://localhost:1001/scu"), PackageScu(Guid.NewGuid(), "grpc://localhost:2000"));

            CreateClient(provider, "rest://localhost:1001/scu").Should().BeSameAs(provider.GetById<IITSSCD>(id));
        }

        [Fact]
        public async Task CreateClient_UnknownUrlWithSingleScu_ShouldFallBackToIt()
        {
            var provider = await StartedAsync(PackageScu(Guid.NewGuid(), "grpc://localhost:1000"));

            CreateClient(provider, "grpc://localhost:9999").Should().BeSameAs(provider.GetById<IITSSCD>(null));
        }

        [Fact]
        public async Task CreateClient_UnknownUrlWithMultipleScus_ShouldNotGuessAndThrowNotSupported()
        {
            var provider = await StartedAsync(PackageScu(Guid.NewGuid(), "grpc://localhost:1000"), PackageScu(Guid.NewGuid(), "grpc://localhost:2000"));

            var act = () => CreateClient(provider, "net.tcp://localhost:1/scu");

            act.Should().Throw<NotSupportedException>();
        }

        [Fact]
        public async Task CreateClient_UnknownUrlWithoutScus_ShouldThrowNotSupported()
        {
            var provider = await StartedAsync();

            var act = () => CreateClient(provider, "grpc://localhost:1000");

            act.Should().Throw<NotSupportedException>();
        }

        [Fact]
        public async Task GetById_SigningUrlOfEachMarket_ShouldCreateTheSigningClient()
        {
            var provider = await StartedAsync();

            provider.GetById<IPLSSCD>(Guid.NewGuid(), "https://signing.fiskaltrust.pl").Should().BeOfType<SigningIPLSSCD>();
            provider.GetById<IBESSCD>(Guid.NewGuid(), "https://signing-sandbox.fiskaltrust.be").Should().BeOfType<SigningIBESSCD>();
            provider.GetById<IESSSCD>(null, "https://signing.fiskaltrust.es").Should().BeOfType<SigningESSSCD>();
        }

        [Fact]
        public async Task GetById_SigningUrlOfAnotherMarket_ShouldThrow()
        {
            var provider = await StartedAsync();

            var act = () => provider.GetById<IPLSSCD>(null, "https://signing.fiskaltrust.be");

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public async Task GetById_RegisteredId_ShouldReturnStartedScu()
        {
            var id = Guid.NewGuid();
            var provider = await StartedAsync(PackageScu(id, "grpc://localhost:1000"), PackageScu(Guid.NewGuid(), "grpc://localhost:2000"));

            provider.GetById<IITSSCD>(id).Should().BeSameAs(CreateClient(provider, "grpc://localhost:1000"));
        }

        [Fact]
        public async Task GetById_IdAndUrl_ShouldResolveTheIdFirst()
        {
            var id = Guid.NewGuid();
            var provider = await StartedAsync(PackageScu(id, "grpc://localhost:1000"), PackageScu(Guid.NewGuid(), "grpc://localhost:2000"));

            provider.GetById<IITSSCD>(id, "grpc://localhost:2000").Should().BeSameAs(CreateClient(provider, "grpc://localhost:1000"));
            provider.GetById<IITSSCD>(id, SigningIt).Should().BeSameAs(CreateClient(provider, "grpc://localhost:1000"));
        }

        [Fact]
        public async Task GetById_UnknownIdWithRegisteredUrl_ShouldResolveTheUrl()
        {
            var provider = await StartedAsync(PackageScu(Guid.NewGuid(), "grpc://localhost:1000"), PackageScu(Guid.NewGuid(), "grpc://localhost:2000"));

            provider.GetById<IITSSCD>(Guid.NewGuid(), "grpc://localhost:2000").Should().BeSameAs(CreateClient(provider, "grpc://localhost:2000"));
        }

        [Fact]
        public async Task GetById_UnknownIdAndSigningUrl_ShouldCreateTheSigningClient()
        {
            var provider = await StartedAsync(PackageScu(Guid.NewGuid(), "grpc://localhost:1000"), PackageScu(Guid.NewGuid(), "grpc://localhost:2000"));

            provider.GetById<IITSSCD>(Guid.NewGuid(), SigningIt).Should().BeOfType<SigningITITSSCD>();
        }

        [Fact]
        public async Task GetById_UnknownIdWithSingleScu_ShouldFallBackToIt()
        {
            var provider = await StartedAsync(PackageScu(Guid.NewGuid(), "grpc://localhost:1000"));

            var scu = CreateClient(provider, "grpc://localhost:1000");
            provider.GetById<IITSSCD>(Guid.NewGuid()).Should().BeSameAs(scu);
            provider.GetById<IITSSCD>(null).Should().BeSameAs(scu);
        }

        [Fact]
        public async Task GetById_UnknownIdWithMultipleScus_ShouldThrow()
        {
            var provider = await StartedAsync(PackageScu(Guid.NewGuid(), "grpc://localhost:1000"), PackageScu(Guid.NewGuid(), "grpc://localhost:2000"));

            var act = () => provider.GetById<IITSSCD>(Guid.NewGuid());

            act.Should().Throw<InvalidOperationException>();
        }

        [Fact]
        public async Task GetById_ScuOfAnotherMarket_ShouldNotBeUsed()
        {
            var provider = await StartedAsync(PackageScu(Guid.NewGuid(), "grpc://localhost:1000"));

            var act = () => provider.GetById<IATSSCD>(null);

            act.Should().Throw<InvalidOperationException>();
        }
    }
}
