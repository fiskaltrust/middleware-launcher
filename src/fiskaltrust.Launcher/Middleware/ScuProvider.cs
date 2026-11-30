using fiskaltrust.ifPOS.v1.at;
using fiskaltrust.ifPOS.v1.de;
using fiskaltrust.ifPOS.v1.it;
using fiskaltrust.ifPOS.v2.es;
using fiskaltrust.ifPOS.v2.pl;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Middleware.Signing;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.storage.serialization.V0;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Starts the signature creation devices of the cashbox in-process and holds them for the queue, so that the queue talks to them
    /// directly instead of going through a network endpoint. The packages are not downloaded and hosted in a process each (like the run command does),
    /// but are referenced as projects (see <see cref="CreateScuBootstrapper"/>, every SCU package that should be usable needs to be referenced in the csproj of the launcher and be listed there).
    /// SCUs that are hosted by the fiskaltrust signing services (see <see cref="SigningScu"/>) are never started, and do not have to be part of the cashbox:
    /// if a queue asks for an SCU with a signing url, a client of the signing service is created for it.
    /// The host starts this before the <see cref="MiddlewareProvider"/> (it is registered before it), so all started SCUs are available once the queue is started
    /// and the provider is only read afterwards. It is therefore not synchronized.
    /// A v2 queue gets its SCU by <see cref="GetById{T}"/>, a v1 queue uses this as <see cref="IClientFactory{T}"/> and addresses its SCU by url.
    /// </summary>
    public class ScuProvider : IHostedService, IDisposable,
        IClientFactory<IDESSCD>, IClientFactory<IITSSCD>, IClientFactory<IATSSCD>
    {
        public static readonly IReadOnlyList<string> SupportedScus = new[]
        {
            "fiskaltrust.Middleware.SCU.DE.Swissbit",
            "fiskaltrust.Middleware.SCU.DE.SwissbitCloudV2",
            "fiskaltrust.Middleware.SCU.DE.FiskalyCertified",
            "fiskaltrust.Middleware.SCU.IT.CustomRTServer",
            "fiskaltrust.Middleware.SCU.IT.CustomRTPrinter",
            "fiskaltrust.Middleware.SCU.IT.EpsonRTPrinter",
            "fiskaltrust.Middleware.SCU.IT.EpsonRTServer",
            "fiskaltrust.Middleware.SCU.PL.PosNet",
        };

        /// <exception cref="NotSupportedException">The package is not referenced by the monolithic launcher.</exception>
        public static IMiddlewareBootstrapper CreateScuBootstrapper(string package) => package switch
        {
            "fiskaltrust.Middleware.SCU.DE.Swissbit" => new fiskaltrust.Middleware.SCU.DE.Swissbit.ScuBootstrapper(),
            "fiskaltrust.Middleware.SCU.DE.SwissbitCloudV2" => new fiskaltrust.Middleware.SCU.DE.SwissbitCloudV2.ScuBootstrapper(),
            "fiskaltrust.Middleware.SCU.DE.FiskalyCertified" => new fiskaltrust.Middleware.SCU.DE.FiskalyCertified.ScuBootstrapper(),
            "fiskaltrust.Middleware.SCU.IT.CustomRTServer" => new fiskaltrust.Middleware.SCU.IT.CustomRTServer.ScuBootstrapper(),
            "fiskaltrust.Middleware.SCU.IT.CustomRTPrinter" => new fiskaltrust.Middleware.SCU.IT.CustomRTPrinter.ScuBootstrapper(),
            "fiskaltrust.Middleware.SCU.IT.EpsonRTPrinter" => new fiskaltrust.Middleware.SCU.IT.EpsonRTPrinter.ScuBootstrapper(),
            "fiskaltrust.Middleware.SCU.IT.EpsonRTServer" => new fiskaltrust.Middleware.SCU.IT.EpsonRTServer.ScuBootstrapper(),
            "fiskaltrust.Middleware.SCU.PL.PosNet" => new fiskaltrust.Middleware.SCU.PL.PosNet.ScuBootstrapper(),
            _ => throw new NotSupportedException($"The SCU package '{package}' is not supported by the monolithic launcher. Supported SCU packages: {string.Join(", ", SupportedScus)}."),
        };

        private sealed record Entry(Guid Id, string[] Urls, object Scu);

        private readonly LauncherConfiguration _launcherConfiguration;
        private readonly ftCashBoxConfiguration _cashBoxConfiguration;
        private readonly PackageServiceProviderFactory _packages;
        private readonly ILogger _logger;

        private readonly List<Entry> _scus = new();
        private readonly List<IDisposable> _disposables = new();

        public ScuProvider(ILogger<ScuProvider> logger, LauncherConfiguration launcherConfiguration, ftCashBoxConfiguration cashBoxConfiguration, PackageServiceProviderFactory packages)
        {
            _logger = logger;
            _launcherConfiguration = launcherConfiguration;
            _cashBoxConfiguration = cashBoxConfiguration;
            _packages = packages;
        }

        public Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                foreach (var scu in _cashBoxConfiguration.ftSignaturCreationDevices)
                {
                    Start(scu);
                }
            }
            catch (Exception e)
            {
                // The host does not start anything that comes after this provider and stops with this exception.
                _logger.LogError(e, "Could not start the SCUs of the cashbox.");
                Dispose();
                throw;
            }

            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            Dispose();
            return Task.CompletedTask;
        }

        /// <summary>Stops the SCUs if the host is disposed without being stopped, e.g. because a later service failed to start.</summary>
        public void Dispose()
        {
            for (var i = _disposables.Count - 1; i >= 0; i--)
            {
                try
                {
                    _disposables[i].Dispose();
                }
                catch (Exception e)
                {
                    _logger.LogWarning(e, "Exception while disposing a package.");
                }
            }

            _disposables.Clear();
            _scus.Clear();
        }

        /// <summary>
        /// Resolves the SCU by its id first, then by its url (see <see cref="GetByUrl{T}"/>). The queue might address its SCU by an id we do not know,
        /// e.g. because the id is not configured at all. If there is only one started SCU of this type, there is nothing to confuse it with.
        /// </summary>
        public T GetById<T>(Guid? id, string? url = null) where T : class
        {
            var candidates = Of<T>();

            if (id is { } value && candidates.FirstOrDefault(scu => scu.Id == value) is { } found)
            {
                return (T)found.Scu;
            }

            if (Resolve<T>(url, candidates) is { } byUrl)
            {
                return byUrl;
            }

            if (candidates.Count == 1)
            {
                return (T)candidates[0].Scu;
            }

            throw new InvalidOperationException($"The cashbox does not contain a {typeof(T).Name} with the id {id?.ToString() ?? "(not configured)"}.");
        }

        IDESSCD IClientFactory<IDESSCD>.CreateClient(ClientConfiguration configuration) => GetByUrl<IDESSCD>(configuration);

        IITSSCD IClientFactory<IITSSCD>.CreateClient(ClientConfiguration configuration) => GetByUrl<IITSSCD>(configuration);

        IATSSCD IClientFactory<IATSSCD>.CreateClient(ClientConfiguration configuration) => GetByUrl<IATSSCD>(configuration);


        private T GetByUrl<T>(ClientConfiguration configuration) where T : class
        {
            if (configuration is null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            var candidates = Of<T>();

            if (Resolve<T>(configuration.Url, candidates) is { } byUrl)
            {
                return byUrl;
            }

            // The queue might address the SCU by another url of the same package than we registered it with,
            // e.g. by the grpc instead of the rest one. If there is only one of this type, there is nothing to confuse it with.
            if (candidates.Count == 1)
            {
                return (T)candidates[0].Scu;
            }

            throw new NotSupportedException($"The cashbox does not contain a {typeof(T).Name} for the url {configuration.Url}, and SCUs that are not part of the cashbox can not be reached over the network.");
        }

        /// <summary>A client of the signing service if the url is one, otherwise the started SCU that has this url.</summary>
        private T? Resolve<T>(string? url, List<Entry> candidates) where T : class
        {
            if (url is null)
            {
                return null;
            }

            if (CreateSigning(url) is { } signing)
            {
                return signing as T;
            }

            return candidates.FirstOrDefault(scu => scu.Urls.Any(scuUrl => Normalize(scuUrl).Equals(Normalize(url), StringComparison.OrdinalIgnoreCase)))?.Scu as T;
        }

        private List<Entry> Of<T>() => _scus.Where(scu => scu.Scu is T).ToList();

        private static string Normalize(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.ToString() : url.Trim();

        private void Start(PackageConfiguration scuConfiguration)
        {
            var urls = scuConfiguration.Url ?? [];

            if (urls.Any(IsSigning))
            {
                _logger.LogInformation("The package {Package} ({Id}) is hosted by the signing service and is not started, the queue connects to it directly.", scuConfiguration.Package, scuConfiguration.Id);
                return;
            }

            var bootstrapper = CreateScuBootstrapper(scuConfiguration.Package);
            var provider = _packages.Create(bootstrapper, scuConfiguration, scuConfiguration.Package);
            _disposables.Add((IDisposable)provider);

            var scu = (object?)provider.GetService<IDESSCD>()
                ?? (object?)provider.GetService<IITSSCD>()
                ?? (object?)provider.GetService<IATSSCD>()
                ?? (object?)provider.GetService<IPLSSCD>()
                ?? throw new InvalidOperationException($"Could not resolve an SCU of a supported market from the package {scuConfiguration.Package}. (Currently supported are DE, IT, AT and PL)");

            _scus.Add(new Entry(scuConfiguration.Id, urls, scu));
            _logger.LogInformation("Started package {Package} ({Id}).", scuConfiguration.Package, scuConfiguration.Id);
        }

        private static bool IsSigning(string? url)
            => SigningATSSCD.ShouldUse(url) || SigningITITSSCD.ShouldUse(url) || SigningIBESSCD.ShouldUse(url) || SigningESSSCD.ShouldUse(url) || SigningIPLSSCD.ShouldUse(url);

        /// <summary>A new client of the signing service if the url is the one of a signing service, whose market tells which client it is.</summary>
        private object? CreateSigning(string url)
        {
            var configuration = new ClientConfiguration { Url = url, UrlType = "https" };
            var cashBoxId = _launcherConfiguration.CashboxId!.Value;
            var accessToken = _launcherConfiguration.AccessToken!;

            if (SigningATSSCD.ShouldUse(url))
            {
                return new SigningATSSCD(cashBoxId, accessToken, configuration);
            }

            if (SigningITITSSCD.ShouldUse(url))
            {
                return new SigningITITSSCD(cashBoxId, accessToken, configuration);
            }

            if (SigningIBESSCD.ShouldUse(url))
            {
                return new SigningIBESSCD(cashBoxId, accessToken, configuration);
            }

            if (SigningESSSCD.ShouldUse(url))
            {
                return new SigningESSSCD(cashBoxId, accessToken, configuration);
            }

            if (SigningIPLSSCD.ShouldUse(url))
            {
                return new SigningIPLSSCD(cashBoxId, accessToken, configuration);
            }

            return null;
        }
    }
}
