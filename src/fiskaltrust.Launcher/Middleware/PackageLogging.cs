using Serilog.Core;
using Serilog.Events;
using Serilog.Extensions.Logging;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// The run command hosts every package in a process of its own and forwards its logs with the name of the package
    /// (as <c>EnrichedPackage</c>, which the output template of the launcher prints). The monolithic launcher hosts all
    /// packages in one process, so every package gets a logger factory of its own that labels everything it logs the same way.
    /// </summary>
    public static class PackageLogging
    {
        public const string PackageProperty = "EnrichedPackage";

        /// <summary>
        /// Creates a logger factory whose loggers label every event with <paramref name="package"/>. The label is bound to the loggers
        /// (and not to the logging context), so it also applies to what the package logs later on other threads.
        /// It writes to the global logger of the launcher, which is not closed when the factory is disposed.
        /// </summary>
        public static ILoggerFactory CreateFactory(string package)
        {
            // Like the process host service, a leading space separates the package from what precedes it in the output template.
            var logger = Serilog.Log.Logger.ForContext(PackageProperty, " " + package);
            return new SerilogLoggerFactory(logger, dispose: false);
        }
    }

    /// <summary>
    /// Labels the events of the local PosSystem API, which runs on the host of the launcher and so has no logger factory of its own, by the
    /// category they are logged under. It has to be added to the root logger, which sees the events with their <c>SourceContext</c>.
    /// </summary>
    public class PosSystemApiLabelEnricher : ILogEventEnricher
    {
        private static readonly string[] CategoryPrefixes = ["fiskaltrust.Api.PosSystem", "fiskaltrust.Launcher.Middleware.LocalPosSystemApi"];

        public void Enrich(LogEvent logEvent, ILogEventPropertyFactory propertyFactory)
        {
            if (logEvent.Properties.TryGetValue(Serilog.Core.Constants.SourceContextPropertyName, out var context)
                && context is ScalarValue { Value: string category }
                && CategoryPrefixes.Any(prefix => category.StartsWith(prefix, StringComparison.Ordinal)))
            {
                logEvent.AddPropertyIfAbsent(propertyFactory.CreateProperty(PackageLogging.PackageProperty, " fiskaltrust.Api.PosSystem"));
            }
        }
    }
}
