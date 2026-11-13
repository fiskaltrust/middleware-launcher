using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.ifPOS.v1;
using fiskaltrust.ifPOS.v1.at;
using fiskaltrust.ifPOS.v1.de;
using fiskaltrust.ifPOS.v1.it;
using fiskaltrust.ifPOS.v2.pl;
using fiskaltrust.Launcher.Clients;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Launcher.Middleware.Helipad;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.Middleware.Localization.v2;
using fiskaltrust.Middleware.Localization.v2.Interface;
using fiskaltrust.Middleware.Storage.SQLite;
using fiskaltrust.storage.serialization.V0;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Starts the packages of the cashbox in-process: first the signature creation devices, then the queue.
    /// The packages are not downloaded and hosted in a process each (like the run command does), but are referenced as projects
    /// (see <see cref="MiddlewarePackages"/>) and are connected to each other directly instead of over a network endpoint.
    /// The host calls <see cref="StartAsync"/> of the hosted services one after the other in the order they were registered, so
    /// everything that is registered after this provider can rely on <see cref="Client"/> being available once its own start is called.
    /// </summary>
    public class MiddlewareProvider : IMiddlewareClientProvider, IHostedService, IDisposable
    {
        private static readonly string[] V2QueueMarkets = ["PL", "EU"];

        private readonly LauncherConfiguration _launcherConfiguration;
        private readonly ftCashBoxConfiguration _cashBoxConfiguration;
        private readonly ILogger _logger;

        private readonly InProcessScuRegistry _scus = new();
        private readonly List<IDisposable> _disposables = new();

        private IPOS? _pos;
        private POSV2? _posV2;
        private IMiddlewareClient? _client;
        private PackageServiceProviderFactory _packages = null!;

        public MiddlewareProvider(ILogger<MiddlewareProvider> logger, LauncherConfiguration launcherConfiguration, ftCashBoxConfiguration cashBoxConfiguration)
        {
            _logger = logger;
            _launcherConfiguration = launcherConfiguration;
            _cashBoxConfiguration = cashBoxConfiguration;
        }

        /// <summary>The client of the queue. Only available once all packages are started.</summary>
        public IMiddlewareClient Client => _client ?? throw new InvalidOperationException("The packages of the cashbox are not started yet.");

        public Task StartAsync(CancellationToken cancellationToken)
        {
            try
            {
                if (_cashBoxConfiguration.ftQueues.Length != 1)
                {
                    throw new ArgumentException("The monolithic launcher supports exactly one queue per cashbox.");
                }

                // Captured before the package configurations are processed, so that all packages get the configuration as it was downloaded.
                _packages = new PackageServiceProviderFactory(_launcherConfiguration, _cashBoxConfiguration.Serialize());

                foreach (var scu in _cashBoxConfiguration.ftSignaturCreationDevices)
                {
                    StartScu(scu);
                }

                StartQueue(_cashBoxConfiguration.ftQueues[0]);

                foreach (var helper in _cashBoxConfiguration.helpers)
                {
                    SkipHelper(helper);
                }

                _client = _posV2 is not null ? InProcessMiddlewareClient.FromV2(_posV2) : InProcessMiddlewareClient.FromV1(_pos!);
            }
            catch (Exception e)
            {
                // The host does not start anything that comes after this provider and stops with this exception.
                _logger.LogError(e, "Could not start the packages of the cashbox.");
                DisposePackages();
                throw;
            }

            return Task.CompletedTask;
        }

        public Task StopAsync(CancellationToken cancellationToken)
        {
            DisposePackages();
            return Task.CompletedTask;
        }

        /// <summary>Stops the packages if the host is disposed without being stopped, e.g. because a later service failed to start.</summary>
        public void Dispose() => DisposePackages();

        private void DisposePackages()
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
        }

        private void StartScu(PackageConfiguration scuConfiguration)
        {
            var bootstrapper = MiddlewarePackages.CreateScuBootstrapper(scuConfiguration.Package);
            var provider = Bootstrap(bootstrapper, scuConfiguration, scuConfiguration.Package);

            object scu = (object?)provider.GetService<IDESSCD>()
                ?? (object?)provider.GetService<IITSSCD>()
                ?? (object?)provider.GetService<IATSSCD>()
                ?? (object?)provider.GetService<IPLSSCD>()
                ?? throw new InvalidOperationException($"Could not resolve an SCU of a supported market from the package {scuConfiguration.Package}. (Currently supported are DE, IT, AT and PL)");

            _scus.Add(scuConfiguration.Url, scu);
            _logger.LogInformation("Started package {Package} ({Id}).", scuConfiguration.Package, scuConfiguration.Id);
        }


        private void StartQueue(PackageConfiguration queueConfiguration)
        {
            if (queueConfiguration.Package != MiddlewarePackages.SQLiteQueue)
            {
                throw new NotSupportedException($"The queue package '{queueConfiguration.Package}' is not supported by the monolithic launcher. Supported queue packages: {MiddlewarePackages.SQLiteQueue}.");
            }

            var market = GetQueueMarket(queueConfiguration);
            if (V2QueueMarkets.Contains(market))
            {
                StartQueueV2(queueConfiguration, market);
            }
            else
            {
                StartQueueV1(queueConfiguration);
            }

            _logger.LogInformation("Started package {Package} ({Id}).", queueConfiguration.Package, queueConfiguration.Id);
        }

        private void StartQueueV1(PackageConfiguration queueConfiguration)
        {
            var bootstrapper = MiddlewarePackages.CreateQueueBootstrapper(queueConfiguration.Package);
            var provider = Bootstrap(bootstrapper, queueConfiguration, queueConfiguration.Package, services =>
            {
                services.AddSingleton<IClientFactory<IDESSCD>>(new InProcessScuClientFactory<IDESSCD>(_scus, new DESSCDClientFactory(_launcherConfiguration), _logger));
                services.AddSingleton<IClientFactory<IITSSCD>>(new InProcessScuClientFactory<IITSSCD>(_scus, new ITSSCDClientFactory(_launcherConfiguration), _logger));
                services.AddSingleton<IClientFactory<IATSSCD>>(new InProcessScuClientFactory<IATSSCD>(_scus, new ATSSCDClientFactory(_launcherConfiguration), _logger));
            });

            _pos = provider.GetRequiredService<IPOS>();
        }

        private void StartQueueV2(PackageConfiguration queueConfiguration, string market)
        {
            var configuration = _packages.ProcessConfiguration(queueConfiguration);
            var loggerFactory = PackageLogging.CreateFactory(MiddlewarePackages.QueueV2Package(market));
            var storageProvider = new SQLiteStorageProvider(loggerFactory, queueConfiguration.Id, configuration, new SQLiteStorageConfiguration());

            IV2QueueBootstrapper bootstrapper = market switch
            {
                "PL" => new fiskaltrust.Middleware.Localization.QueuePL.QueuePLBootstrapper(
                    queueConfiguration.Id,
                    loggerFactory,
                    configuration,
                    _scus.FirstOrDefault<IPLSSCD>() ?? throw new InvalidOperationException("A queue of the market PL needs a PL signature creation device (e.g. fiskaltrust.Middleware.SCU.PL.PosNet) in the same cashbox."),
                    storageProvider),
                "EU" => new fiskaltrust.Middleware.Localization.QueueEU.QueueEUBootstrapper(queueConfiguration.Id, loggerFactory, configuration, storageProvider),
                _ => throw new NotSupportedException($"The market {market} of the queue {queueConfiguration.Id} is not supported for v2."),
            };

            _posV2 = new POSV2(bootstrapper);
        }

        private void SkipHelper(PackageConfiguration helperConfiguration)
        {
            // The PosSystem API is started by the PosSystemApiProvider, as it needs the queue to be started.
            if (helperConfiguration.Package == MiddlewarePackages.LocalPosSystemApiHelper)
            {
                return;
            }

            // The upload to Helipad is done by the HelipadUploader, which takes its settings from the configuration of this helper.
            if (helperConfiguration.Package == MiddlewarePackages.HelipadHelper)
            {
                return;
            }

            _logger.LogWarning("The helper package {Package} ({Id}) is not supported by the monolithic launcher and is skipped.", helperConfiguration.Package, helperConfiguration.Id);
        }

        private IServiceProvider Bootstrap(IMiddlewareBootstrapper bootstrapper, PackageConfiguration packageConfiguration, string loggingPackage, Action<IServiceCollection>? configureServices = null)
        {
            var provider = _packages.Create(bootstrapper, packageConfiguration, loggingPackage, configureServices);
            _disposables.Add((IDisposable)provider);
            return provider;
        }

        private static string GetQueueMarket(PackageConfiguration queueConfiguration)
        {
            const string key = "init_ftQueue";
            if (!queueConfiguration.Configuration.TryGetValue(key, out var value) || value is null)
            {
                throw new ArgumentException($"The configuration of the queue {queueConfiguration.Id} must contain the '{key}' parameter.");
            }

            using var document = JsonDocument.Parse(value.ToString()!);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                throw new ArgumentException($"The '{key}' parameter of the queue {queueConfiguration.Id} must be a json array.");
            }

            // Properties are matched case insensitive, as the queue does.
            static string? GetString(JsonElement element, string name)
                => element.ValueKind == JsonValueKind.Object
                    && element.EnumerateObject().FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value is { ValueKind: JsonValueKind.String } property
                    ? property.GetString()
                    : null;

            var queues = document.RootElement.EnumerateArray().ToList();
            var queue = queues.FirstOrDefault(q => Guid.TryParse(GetString(q, "ftQueueId"), out var id) && id == queueConfiguration.Id);
            return GetString(queue.ValueKind == JsonValueKind.Object ? queue : queues.FirstOrDefault(), "CountryCode")
                ?? throw new ArgumentException($"The '{key}' parameter of the queue {queueConfiguration.Id} does not contain a country code.");
        }
    }
}
