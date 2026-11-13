using System.Collections.Concurrent;
using fiskaltrust.ifPOS.v1;
using fiskaltrust.Middleware.Abstractions;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Holds the signature creation devices that are running in this process, so that queues can talk to them directly
    /// instead of going through a network endpoint. An SCU is registered under all of its configured URLs.
    /// </summary>
    public class InProcessScuRegistry
    {
        private readonly ConcurrentDictionary<string, object> _scus = new(StringComparer.OrdinalIgnoreCase);
        private readonly List<object> _all = new();

        public void Add(IEnumerable<string> urls, object scu)
        {
            lock (_all)
            {
                _all.Add(scu);
            }

            foreach (var url in urls)
            {
                _scus[Normalize(url)] = scu;
            }
        }

        public bool TryGet<T>(string? url, out T scu) where T : class
        {
            if (url is not null && _scus.TryGetValue(Normalize(url), out var found) && found is T typed)
            {
                scu = typed;
                return true;
            }

            // The queue might address the SCU by another url of the same package than we registered it with,
            // e.g. by the grpc instead of the rest one. If there is only one of this type, there is nothing to confuse it with.
            lock (_all)
            {
                var candidates = _all.OfType<T>().ToList();
                if (candidates.Count == 1)
                {
                    scu = candidates[0];
                    return true;
                }
            }

            scu = null!;
            return false;
        }

        public T? FirstOrDefault<T>() where T : class
        {
            lock (_all)
            {
                return _all.OfType<T>().FirstOrDefault();
            }
        }

        private static string Normalize(string url) => Uri.TryCreate(url, UriKind.Absolute, out var uri) ? uri.ToString() : url.Trim();
    }

    /// <summary>
    /// Resolves the SCU of a queue from the in-process registry and falls back to the regular network clients
    /// of the launcher for SCUs that are hosted elsewhere.
    /// </summary>
    public class InProcessScuClientFactory<T> : IClientFactory<T> where T : class
    {
        private readonly InProcessScuRegistry _registry;
        private readonly IClientFactory<T> _fallback;
        private readonly Microsoft.Extensions.Logging.ILogger? _logger;

        public InProcessScuClientFactory(InProcessScuRegistry registry, IClientFactory<T> fallback, Microsoft.Extensions.Logging.ILogger? logger = null)
        {
            _registry = registry;
            _fallback = fallback;
            _logger = logger;
        }

        public T CreateClient(ClientConfiguration configuration)
        {
            if (configuration is null)
            {
                throw new ArgumentNullException(nameof(configuration));
            }

            if (_registry.TryGet<T>(configuration.Url, out var scu))
            {
                return scu;
            }

            _logger?.LogWarning("No {ScuType} is running in this process for the url {Url} ({UrlType}); connecting to it over the network instead.", typeof(T).Name, configuration.Url, configuration.UrlType);
            return _fallback.CreateClient(configuration);
        }
    }
}
