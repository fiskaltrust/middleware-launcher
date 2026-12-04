using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.storage.serialization.V0;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Configures and builds the services of a package the same way the host of a single package does (see the host command).
    /// </summary>
    public class PackageServiceProviderFactory
    {
        private readonly LauncherConfiguration _launcherConfiguration;
        private readonly string _cashBoxConfigurationJson;

        /// <param name="cashBoxConfigurationJson">The cashbox configuration as it was downloaded, which every package gets as its <c>configuration</c> parameter.</param>
        public PackageServiceProviderFactory(LauncherConfiguration launcherConfiguration, string cashBoxConfigurationJson)
        {
            _launcherConfiguration = launcherConfiguration;
            _cashBoxConfigurationJson = cashBoxConfigurationJson;
        }

        /// <summary>
        /// Configures and builds the services of a package. Everything the package logs is labelled with <paramref name="loggingPackage"/>.
        /// The caller owns the returned provider.
        /// </summary>
        public IServiceProvider Create(IMiddlewareBootstrapper bootstrapper, PackageConfiguration packageConfiguration, string loggingPackage, Action<IServiceCollection>? configureServices = null)
        {
            var configuration = ProcessConfiguration(packageConfiguration);

            var services = new ServiceCollection();
            services.AddSingleton(PackageLogging.CreateFactory(loggingPackage));
            services.AddSingleton(typeof(ILogger<>), typeof(Logger<>));
            configureServices?.Invoke(services);

            bootstrapper.Id = packageConfiguration.Id;
            bootstrapper.Configuration = configuration;
            bootstrapper.ConfigureServices(services);

            return services.BuildServiceProvider();
        }

        /// <summary>
        /// Adds the defaults every package gets from the launcher. A copy is returned, so the configuration of the cashbox stays untouched.
        /// </summary>
        public Dictionary<string, object> ProcessConfiguration(PackageConfiguration packageConfiguration)
        {
            var defaults = new Dictionary<string, object>
            {
                { "cashboxid", _launcherConfiguration.CashboxId! },
                { "accesstoken", _launcherConfiguration.AccessToken! },
                { "useoffline", _launcherConfiguration.UseOffline!.Value },
                { "sandbox", _launcherConfiguration.Sandbox! },
                { "configuration", _cashBoxConfigurationJson },
                { "servicefolder", Path.Combine(_launcherConfiguration.ServiceFolder!, "service") },
            };

            if (_launcherConfiguration.Proxy is not null)
            {
                defaults.Add("proxy", _launcherConfiguration.Proxy);
            }

            var configuration = new Dictionary<string, object>(packageConfiguration.Configuration);
            foreach (var entry in defaults)
            {
                configuration.TryAdd(entry.Key, entry.Value);
            }

            foreach (var key in configuration.Keys.Where(key => key.Equals("connectionstring", StringComparison.OrdinalIgnoreCase)).ToList())
            {
                configuration[key] = $"raw:{configuration[key]}";
            }

            // The packages of the single package hosts only ever see strings.
            return configuration.ToDictionary(entry => entry.Key, entry => (object)entry.Value.ToString()!);
        }
    }
}
