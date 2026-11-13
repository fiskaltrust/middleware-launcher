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
}
