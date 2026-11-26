using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.Api.PosSystem.Core.Models;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.storage.serialization.V0;

namespace fiskaltrust.Launcher.Middleware.Helipad
{
    /// <summary>
    /// Uploads the journals and the configuration of the queue to Helipad. This is the launcher-internal counterpart of the
    /// Helipad helper and follows the uploader of the CloudCashbox, but only serves the one queue of the cashbox:
    /// it uploads periodically, every <see cref="HelipadHelperConfiguration.Interval"/>.
    /// It reads from the queue through the <see cref="IMiddlewareClient"/>, which is available once the host started the
    /// <see cref="MiddlewareProvider"/> (registered before this uploader).
    /// </summary>
    public class HelipadUploader : BackgroundService
    {
        private const string EchoMessage = "Hello World!";
        private const long ConfigurationJournalType = 0xFF;
        private const string JournalDEEntity = "journalde";

        private static readonly KeyValuePair<long, string>[] ReadEntities =
        [
            new(0x01, "actionjournal"),
            new(0x02, "receiptjournal"),
            new(0x03, "queueitem"),
            new(0x4154, "journalat"),
            new(0x4445, JournalDEEntity),
            new(0x4652, "journalfr"),
        ];

        // The order the lists of the configuration are uploaded in. The property names are matched case insensitively.
        private static readonly (string Property, string Path)[] ConfigurationLists =
        [
            ("QueueList", "queue"),
            ("QueueATList", "queueat"),
            ("QueueFRList", "queuefr"),
            ("QueueDEList", "queuede"),
            ("SignaturCreationUnitATList", "signaturcreationunitat"),
            ("SignaturCreationUnitDEList", "signaturcreationunitde"),
            ("SignaturCreationUnitFRList", "signaturcreationunitfr"),
        ];

        private readonly IMiddlewareClientProvider _middleware;
        private readonly IHelipadService _helipadService;
        private readonly HelipadHelperConfiguration _configuration;
        private readonly MiddlewareRequestOptions _requestOptions;
        private readonly ILogger _logger;
        private bool _useV2;

        /// <param name="middleware">Gives access to the client of the queue to read from. The client is read when the uploader is started, as the host constructs all hosted services before it starts the first one, and the client only exists once the middleware is started.</param>
        /// <param name="launcherConfiguration">Provides the cashbox id and the access token the requests to the middleware are made with.</param>
        public HelipadUploader(IMiddlewareClientProvider middleware, IHelipadService helipadService, HelipadHelperConfiguration configuration, LauncherConfiguration launcherConfiguration, ILogger logger)
        {
            _middleware = middleware;
            _helipadService = helipadService;
            _configuration = configuration;
            _logger = logger;

            // Only the cashbox id and the access token are read from the options by the clients; the country code and the cashbox
            // configuration only decide how the http client routes to the v0 / v1 / v2 endpoints, which the in-process client does not do.
            _requestOptions = new MiddlewareRequestOptions(new ValidatedCredentials(launcherConfiguration.CashboxId!.Value, launcherConfiguration.AccessToken!, new ftCashBoxConfiguration(), string.Empty));
        }

        /// <summary>
        /// Uploads every interval until the launcher stops, the first time after one interval (like the Helipad helper does).
        /// A failed upload is logged and simply tried again with the next one.
        /// </summary>
        protected override async Task ExecuteAsync(CancellationToken cancellationToken)
        {
            _logger.LogInformation("Uploading the journals of the queue to Helipad every {Interval}.", _configuration.Interval);

            using var timer = new PeriodicTimer(_configuration.Interval);
            try
            {
                while (await timer.WaitForNextTickAsync(cancellationToken))
                {
                    try
                    {
                        await ProcessUploadAsync(cancellationToken);
                    }
                    catch (Exception e) when (!cancellationToken.IsCancellationRequested)
                    {
                        _logger.LogError(e, "Failed to process the upload to Helipad.");
                    }
                }
            }
            catch (OperationCanceledException)
            {
                // The launcher is shutting down.
            }
        }

        /// <summary>
        /// Stops the periodic upload and then uploads one last time, so what happened since the last upload is not left behind.
        /// The host stops the services in reverse order, so the queue is still running at this point. The final upload is bounded
        /// by the shutdown timeout of the host (<paramref name="cancellationToken"/>) and never fails the shutdown.
        /// </summary>
        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            var wasStarted = ExecuteTask is not null;

            await base.StopAsync(cancellationToken);

            if (!wasStarted)
            {
                return;
            }

            try
            {
                _logger.LogInformation("Uploading the journals of the queue to Helipad before shutting down.");
                await ProcessUploadAsync(cancellationToken);
            }
            catch (OperationCanceledException)
            {
                _logger.LogWarning("The final upload to Helipad was not finished before the shutdown timeout.");
            }
            catch (Exception e)
            {
                _logger.LogError(e, "Failed to process the final upload to Helipad.");
            }
        }

        public async Task ProcessUploadAsync(CancellationToken cancellationToken = default)
        {
            await EchoAsync();

            try
            {
                await UploadConfigurationEntitiesAsync(cancellationToken);
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                _logger.LogWarning(e, "Error while pushing configuration data.");
                _configuration.StartRecordCount = _configuration.StartRecordCount / 2 + 1;
            }

            var oldReadCount = _configuration.StartRecordCount;
            foreach (var entity in ReadEntities)
            {
                if (entity.Value == JournalDEEntity)
                {
                    await UploadEntityAsync(entity, _configuration.RecordCountJournalDE, count => _configuration.RecordCountJournalDE = count, cancellationToken);
                }
                else
                {
                    await UploadEntityAsync(entity, _configuration.StartRecordCount, count => _configuration.StartRecordCount = count, cancellationToken);
                }
            }

            if (oldReadCount == _configuration.StartRecordCount && _configuration.StartRecordCount < _configuration.MaxReadCount)
            {
                _configuration.StartRecordCount += 50;
            }
        }

        private async Task UploadEntityAsync(KeyValuePair<long, string> entity, int recordCount, Action<int> setRecordCount, CancellationToken cancellationToken)
        {
            try
            {
                await UploadEntityCoreAsync(entity, recordCount, cancellationToken);
            }
            catch (Exception e) when (!cancellationToken.IsCancellationRequested)
            {
                if (e is HelipadException helipadException)
                {
                    _logger.LogError(e, "Error while pushing entity data ({EntityKey}, {EntityValue}) - HttpStatusCode: {StatusCode}", entity.Key, entity.Value, helipadException.StatusCode);
                }
                else
                {
                    _logger.LogError(e, "Error while pushing entity data ({EntityKey}, {EntityValue})", entity.Key, entity.Value);
                }

                // Smaller chunks are less likely to fail again.
                setRecordCount(recordCount / 2 + 1);
            }
        }

        private async Task UploadEntityCoreAsync(KeyValuePair<long, string> entity, int recordCount, CancellationToken cancellationToken)
        {
            var pointer = await _helipadService.GetPointerAsync(entity.Value, cancellationToken);

            var data = await ReadJournalAsync(entity.Key, pointer + 1, -recordCount, cancellationToken);

            if (data.Length == 0)
            {
                return;
            }

            using (var stream = new MemoryStream(data))
            {
                await _helipadService.UploadDataAsync(stream, entity.Value, cancellationToken);
            }
        }

        private async Task UploadConfigurationEntitiesAsync(CancellationToken cancellationToken)
        {
            var data = await ReadJournalAsync(ConfigurationJournalType, 0, 0, cancellationToken);

            if (data.Length == 0)
            {
                return;
            }

            using var document = JsonDocument.Parse(data);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return;
            }

            foreach (var (property, path) in ConfigurationLists)
            {
                var list = document.RootElement.EnumerateObject().FirstOrDefault(p => p.Name.Equals(property, StringComparison.OrdinalIgnoreCase)).Value;
                if (list.ValueKind != JsonValueKind.Array)
                {
                    continue;
                }

                foreach (var item in list.EnumerateArray())
                {
                    await _helipadService.UploadConfigurationItemAsync(path, item.GetRawText(), cancellationToken);
                }
            }
        }

        /// <summary>
        /// The queue serves either the v1 or the v2 api. Which one is found out with the first echo (v1 first) and remembered.
        /// </summary>
        private async Task EchoAsync()
        {
            var middleware = _middleware.Client;

            string? v1Error = null;
            if (!_useV2)
            {
                var (response, error) = await middleware.EchoAsync(_requestOptions, new ifPOS.v1.EchoRequest { Message = EchoMessage });
                if (error is null && response is not null)
                {
                    return;
                }

                v1Error = error ?? "Sending echo to middleware returned null.";
            }

            var (responseV2, errorV2) = await middleware.EchoV2Async(_requestOptions, new ifPOS.v2.EchoRequest { Message = EchoMessage });
            if (errorV2 is null && responseV2 is not null)
            {
                _useV2 = true;
                return;
            }

            _useV2 = false;
            throw new InvalidOperationException($"Sending echo to middleware failed. {(v1Error is null ? string.Empty : $"v1: {v1Error} ")}v2: {errorV2 ?? "returned null."}");
        }

        private async Task<byte[]> ReadJournalAsync(long journalType, long from, long to, CancellationToken cancellationToken)
        {
            var middleware = _middleware.Client;

            var (data, _, error) = _useV2
                ? await middleware.JournalV2Async(_requestOptions, new ifPOS.v2.JournalRequest { ftJournalType = (ifPOS.v2.Cases.JournalType) journalType, From = from, To = to })
                : await middleware.JournalAsync(_requestOptions, new ifPOS.v1.JournalRequest { ftJournalType = journalType, From = from, To = to, MaxChunkSize = _configuration.MaxJournalChunkSize });

            if (error is not null)
            {
                throw new InvalidOperationException($"Reading the journal {journalType:X} from the middleware failed: {error}");
            }

            if (data is null)
            {
                return [];
            }

            await using (data)
            {
                using var buffer = new MemoryStream();
                await data.CopyToAsync(buffer, cancellationToken);
                return buffer.ToArray();
            }
        }
    }
}
