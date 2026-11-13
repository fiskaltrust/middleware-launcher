using fiskaltrust.Middleware.Abstractions;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// The packages the monolithic launcher can host. Instead of downloading the packages and starting them in a process each
    /// (like the run command does), the packages are referenced as projects and instantiated in-process, so every
    /// package that should be usable needs to be listed here (and referenced in the csproj of the launcher).
    /// </summary>
    public static class MiddlewarePackages
    {
        public const string SQLiteQueue = "fiskaltrust.Middleware.Queue.SQLite";
        public const string HelipadHelper = "fiskaltrust.Middleware.Helper.Helipad";
        public const string LocalPosSystemApiHelper = "fiskaltrust.Middleware.Helper.LocalPosSystemApi";

        /// <summary>The name the PosSystem API logs with.</summary>
        public const string PosSystemApi = "fiskaltrust.Api.PosSystem";

        /// <summary>The name a v2 queue (it is not a package of its own but part of the localization of its market) logs with.</summary>
        public static string QueueV2Package(string market) => $"fiskaltrust.Middleware.Localization.Queue{market}";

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

        /// <summary>The v1 queue (<see cref="ifPOS.v1.IPOS"/>). The v2 queues are created by <see cref="MiddlewareProvider"/>, as they need to be given their SCU and storage.</summary>
        public static IMiddlewareBootstrapper CreateQueueBootstrapper(string package) => package switch
        {
            SQLiteQueue => new fiskaltrust.Middleware.Queue.SQLite.PosBootstrapper(),
            _ => throw new NotSupportedException($"The queue package '{package}' is not supported by the monolithic launcher. Supported queue packages: {SQLiteQueue}."),
        };
    }
}
