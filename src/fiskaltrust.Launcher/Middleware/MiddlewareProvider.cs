using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.ifPOS.v1;
using fiskaltrust.ifPOS.v1.at;
using fiskaltrust.ifPOS.v1.de;
using fiskaltrust.ifPOS.v1.it;
using fiskaltrust.ifPOS.v2.be;
using fiskaltrust.ifPOS.v2.es;
using fiskaltrust.ifPOS.v2.pl;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Common.Extensions;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.Middleware.Localization.v2;
using fiskaltrust.Middleware.Localization.v2.Interface;
using fiskaltrust.Middleware.Storage.SQLite;
using fiskaltrust.storage.serialization.V0;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Starts the queue of the cashbox in-process. The package is not downloaded and hosted in a process (like the run command does),
    /// but is referenced as project and is connected to its SCU directly instead of over a network endpoint.

    /// The SCUs are started by the <see cref="ScuProvider"/>, which the host starts before this provider, and which is the only thing the queue uses of them.
    /// The host calls <see cref="StartAsync"/> of the hosted services one after the other in the order they were registered, so
    /// everything that is registered after this provider can rely on <see cref="Client"/> being available once its own start is called.
    /// </summary>
    public class MiddlewareProvider : IMiddlewareClientProvider, IHostedService, IDisposable
    {
        public const string SQLiteQueue = "fiskaltrust.Middleware.Queue.SQLite";
        public const string HelipadHelper = "fiskaltrust.Middleware.Helper.Helipad";
        public const string LocalPosSystemApiHelper = "fiskaltrust.Middleware.Helper.LocalPosSystemApi";


        private readonly ftCashBoxConfiguration _cashBoxConfiguration;
        private readonly ScuProvider _scus;
        private readonly PackageServiceProviderFactory _packages;
        private readonly ILogger _logger;

        private readonly List<IDisposable> _disposables = new();

        private IMiddlewareClient? _client;

        public MiddlewareProvider(ILogger<MiddlewareProvider> logger, ftCashBoxConfiguration cashBoxConfiguration, ScuProvider scus, PackageServiceProviderFactory packages)
        {
            _logger = logger;
            _cashBoxConfiguration = cashBoxConfiguration;
            _scus = scus;
            _packages = packages;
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

                _client = StartQueue(_cashBoxConfiguration.ftQueues[0]);

                foreach (var helper in _cashBoxConfiguration.helpers)
                {
                    SkipHelper(helper);
                }
            }
            catch (Exception e)
            {
                // The host does not start anything that comes after this provider and stops with this exception.
                _logger.CouldNotStartCashboxPackages(e);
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
                    _logger.ExceptionWhileDisposingPackage(e);
                }
            }

            _disposables.Clear();
        }

        private IMiddlewareClient StartQueue(PackageConfiguration queueConfiguration)
        {
            if (queueConfiguration.Package != SQLiteQueue)
            {
                throw new NotSupportedException($"The queue package '{queueConfiguration.Package}' is not supported by the monolithic launcher. Supported queue packages: {SQLiteQueue}.");
            }

            var market = GetQueueMarket(queueConfiguration);
            IMiddlewareClient client;
            if (market is "PL" or "EU" or "BE" or "ES" or "DE")
            {
                client = new InProcessMiddlewareClientV2(StartQueueV2(queueConfiguration, market));
            }
            else
            {
                client = new InProcessMiddlewareClientV1(StartQueueV1(queueConfiguration));
            }

            _logger.StartedMonolithicPackage(queueConfiguration.Package, queueConfiguration.Id);
            return client;
        }

        private IPOS StartQueueV1(PackageConfiguration queueConfiguration)
        {
            var bootstrapper = new fiskaltrust.Middleware.Queue.SQLite.PosBootstrapper();
            var provider = Bootstrap(bootstrapper, queueConfiguration, queueConfiguration.Package, services =>
            {
                services.AddSingleton<IClientFactory<IDESSCD>>(_scus);
                services.AddSingleton<IClientFactory<IITSSCD>>(_scus);
                services.AddSingleton<IClientFactory<IATSSCD>>(_scus);
            });

            return provider.GetRequiredService<IPOS>();
        }

        private POSV2 StartQueueV2(PackageConfiguration queueConfiguration, string market)
        {
            var configuration = _packages.ProcessConfiguration(queueConfiguration);
            var loggerFactory = PackageLogging.CreateFactory($"fiskaltrust.Middleware.Localization.Queue{market}");
            var storageProvider = new SQLiteStorageProvider(loggerFactory, queueConfiguration.Id, configuration, new SQLiteStorageConfiguration());

            var (scuId, scuUrl) = GetScu(queueConfiguration, market);

            IV2QueueBootstrapper bootstrapper = market switch
            {
                "PL" => new fiskaltrust.Middleware.Localization.QueuePL.QueuePLBootstrapper(queueConfiguration.Id, loggerFactory, configuration, _scus.GetById<IPLSSCD>(scuId, scuUrl), storageProvider),
                "BE" => new fiskaltrust.Middleware.Localization.QueueBE.QueueBEBootstrapper(queueConfiguration.Id, loggerFactory, configuration, _scus.GetById<IBESSCD>(scuId, scuUrl), storageProvider),
                "ES" => new fiskaltrust.Middleware.Localization.QueueES.QueueESBootstrapper(queueConfiguration.Id, loggerFactory, configuration, _scus.GetById<IESSSCD>(scuId, scuUrl), storageProvider),
                "EU" => new fiskaltrust.Middleware.Localization.QueueEU.QueueEUBootstrapper(queueConfiguration.Id, loggerFactory, configuration, storageProvider),
                "DE" => new fiskaltrust.Middleware.Localization.QueueDE.v2.QueueDEBootstrapper(queueConfiguration.Id, loggerFactory, configuration, _scus, storageProvider),

                _ => throw new NotSupportedException($"The market {market} of the queue {queueConfiguration.Id} is not supported for v2."),
            };

            return new POSV2(bootstrapper);
        }

        private void SkipHelper(PackageConfiguration helperConfiguration)
        {
            // The PosSystem API is served by the web server of the host, which starts after this provider and so needs the queue to be started.
            if (helperConfiguration.Package == LocalPosSystemApiHelper)
            {
                return;
            }

            // The upload to Helipad is done by the HelipadUploader, which takes its settings from the configuration of this helper.
            if (helperConfiguration.Package == HelipadHelper)
            {
                return;
            }

            _logger.HelperPackageSkipped(helperConfiguration.Package, helperConfiguration.Id);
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

            var queues = document.RootElement.EnumerateArray().ToList();
            var queue = queues.FirstOrDefault(q => Guid.TryParse(GetString(q, "ftQueueId"), out var id) && id == queueConfiguration.Id);
            return GetString(queue.ValueKind == JsonValueKind.Object ? queue : queues.FirstOrDefault(), "CountryCode")
                ?? throw new ArgumentException($"The '{key}' parameter of the queue {queueConfiguration.Id} does not contain a country code.");
        }

        /// <summary>
        /// The id of the SCU the queue is configured with (<c>init_ftQueue&lt;market&gt;</c>) and the url of that SCU (<c>init_ftSignaturCreationUnit&lt;market&gt;</c>), if they are configured.
        /// The SCU does not have to be part of the cashbox: the url is enough to reach an SCU hosted by a signing service.
        /// </summary>
        private static (Guid? Id, string? Url) GetScu(PackageConfiguration queueConfiguration, string market)
        {
            var queue = FindInArray(queueConfiguration, $"init_ftQueue{market}", $"ftQueue{market}Id", queueConfiguration.Id);
            var scuId = Guid.TryParse(GetString(queue, $"ftSignaturCreationUnit{market}Id"), out var id) ? id : (Guid?)null;

            var scu = FindInArray(queueConfiguration, $"init_ftSignaturCreationUnit{market}", $"ftSignaturCreationUnit{market}Id", scuId);
            return (scuId, GetString(scu, "Url"));
        }

        /// <summary>The element with the id, or the only element if there is just one. Undefined if there is none.</summary>
        private static JsonElement FindInArray(PackageConfiguration queueConfiguration, string key, string idProperty, Guid? id)
        {
            if (!queueConfiguration.Configuration.TryGetValue(key, out var value) || value is null)
            {
                return default;
            }

            using var document = JsonDocument.Parse(value.ToString()!);
            if (document.RootElement.ValueKind != JsonValueKind.Array)
            {
                return default;
            }

            var elements = document.RootElement.EnumerateArray().ToList();
            var found = elements.FirstOrDefault(e => id is { } wanted && Guid.TryParse(GetString(e, idProperty), out var elementId) && elementId == wanted);
            if (found.ValueKind == JsonValueKind.Undefined && elements.Count == 1)
            {
                found = elements[0];
            }

            // The element is cloned, as it is read after the document is disposed.
            return found.ValueKind == JsonValueKind.Undefined ? default : found.Clone();
        }

        // Properties are matched case insensitive, as the queue does.
        private static string? GetString(JsonElement element, string name)
            => element.ValueKind == JsonValueKind.Object
                && element.EnumerateObject().FirstOrDefault(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase)).Value is { ValueKind: JsonValueKind.String } property
                ? property.GetString()
                : null;
    }
}
