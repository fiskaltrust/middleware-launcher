using System.CommandLine;
using fiskaltrust.Launcher.Common.Configuration;
using Serilog;
using fiskaltrust.Launcher.Common.Extensions;
using fiskaltrust.Launcher.Commands.Helpers;
using fiskaltrust.Launcher.Constants;
using fiskaltrust.Launcher.Middleware.Helipad;
using fiskaltrust.Launcher.Middleware;
using Microsoft.Extensions.Hosting.WindowsServices;



namespace fiskaltrust.Launcher.Commands
{
    public class RunMonolithicCommand : CommonCommand
    {

        public Option<bool> UseOfflineOption { get; } = new("--use-offline");
        public Option<string?> ServiceFolderOption { get; } = new("--service-folder");
        public Option<string?> LauncherDataFolderOption { get; } = new("--launcher-data-folder");
        public Option<Uri?> ConfigurationUrlOption { get; } = new("--configuration-url") { CustomParser = ParsingHelper.Uri };
        public Option<Uri?> PackagesUrlOption { get; } = new("--packages-url") { CustomParser = ParsingHelper.Uri };
        public Option<string?> PackageCacheOption { get; } = new("--package-cache");
        public Option<Uri?> HelipadUrlOption { get; } = new("--helipad-url") { CustomParser = ParsingHelper.Uri };
        public Option<int?> DownloadTimeoutSecOption { get; } = new("--download-timeout-sec");
        public Option<int?> DownloadRetryOption { get; } = new("--download-retry");
        public Option<bool> SslValidationOption { get; } = new("--ssl-validation");
        public Option<string?> ProxyOption { get; } = new("--proxy");
        public Option<int?> ProcessHostPingPeriodSecOption { get; } = new("--processhost-ping-period-sec");
        public Option<string?> CashboxConfigurationFileOption { get; } = new("--cashbox-configuration-file");
        public Option<string?> TlsCertificatePathOption { get; } = new("--tls-certificate-path");
        public Option<string?> TlsCertificateBase64Option { get; } = new("--tls-certificate-base64");
        public Option<string?> TlsCertificatePasswordOption { get; } = new("--tls-certificate-password");
        public Option<bool> UseHttpSysBindingOption { get; } = new("--use-http-sys-binding");
        public Option<bool> UseLegacyDataProtectionOption { get; } = new("--use-legacy-data-protection");

        public RunMonolithicCommand(string name = "run-monolithic", bool addCliOnlyParameters = true) : base(name, addCliOnlyParameters)
        {

            Options.Add(UseOfflineOption);
            Options.Add(ServiceFolderOption);
            Options.Add(LauncherDataFolderOption);
            Options.Add(ConfigurationUrlOption);
            Options.Add(PackagesUrlOption);
            Options.Add(PackageCacheOption);
            Options.Add(HelipadUrlOption);
            Options.Add(DownloadTimeoutSecOption);
            Options.Add(DownloadRetryOption);
            Options.Add(SslValidationOption);
            Options.Add(ProxyOption);
            Options.Add(ProcessHostPingPeriodSecOption);
            Options.Add(CashboxConfigurationFileOption);
            Options.Add(TlsCertificatePathOption);
            Options.Add(TlsCertificateBase64Option);
            Options.Add(TlsCertificatePasswordOption);
            Options.Add(UseHttpSysBindingOption);
            Options.Add(UseLegacyDataProtectionOption);
        }

        public override LauncherConfiguration BindLauncherConfiguration(ParseResult parseResult)
        {
            var configuration = base.BindLauncherConfiguration(parseResult);

            configuration.UseOffline = parseResult.GetFlag(UseOfflineOption);
            configuration.ServiceFolder = parseResult.GetValue(ServiceFolderOption);
            configuration.LauncherDataFolder = parseResult.GetValue(LauncherDataFolderOption);
            configuration.ConfigurationUrl = parseResult.GetValue(ConfigurationUrlOption);
            configuration.PackagesUrl = parseResult.GetValue(PackagesUrlOption);
            configuration.PackageCache = parseResult.GetValue(PackageCacheOption);
            configuration.HelipadUrl = parseResult.GetValue(HelipadUrlOption);
            configuration.DownloadTimeoutSec = parseResult.GetValue(DownloadTimeoutSecOption);
            configuration.DownloadRetry = parseResult.GetValue(DownloadRetryOption);
            configuration.SslValidation = parseResult.GetFlag(SslValidationOption);
            configuration.Proxy = parseResult.GetValue(ProxyOption);
            configuration.ProcessHostPingPeriodSec = parseResult.GetValue(ProcessHostPingPeriodSecOption);
            configuration.CashboxConfigurationFile = parseResult.GetValue(CashboxConfigurationFileOption);
            configuration.TlsCertificatePath = parseResult.GetValue(TlsCertificatePathOption);
            configuration.TlsCertificateBase64 = parseResult.GetValue(TlsCertificateBase64Option);
            configuration.TlsCertificatePassword = parseResult.GetValue(TlsCertificatePasswordOption);
            configuration.UseHttpSysBinding = parseResult.GetFlag(UseHttpSysBindingOption);
            configuration.UseLegacyDataProtection = parseResult.GetFlag(UseLegacyDataProtectionOption);

            return configuration;
        }

        public RunMonolithicOptions BindRunOptions(ParseResult parseResult) => new()
        {

        };
    }

    public class RunMonolithicOptions { }

    public static class RunMonolithicHandler
    {
        public static async Task<int> HandleAsync(CommonOptions commonOptions, CommonProperties commonProperties, RunMonolithicOptions runOptions, RunServices runServices)
        {
            var logger = Log.Logger.ToDotnetLogger();

            StartupLogging(commonProperties, logger);

            var builder = Host.CreateDefaultBuilder()
                .UseSerilog()
                .ConfigureServices((_, services) =>
                {
                    services.Configure<Microsoft.Extensions.Hosting.HostOptions>(opts => opts.ShutdownTimeout = TimeSpan.FromSeconds(30));
                    services.AddSingleton(_ => commonProperties.LauncherConfiguration);

                    services.AddSingleton(_ => commonProperties.CashboxConfiguration);

                    // The host starts the hosted services in the order they are registered and does not start the next one if a start fails:
                    // packages, then the Helipad uploader, then the PosSystem API.
                    services.AddMiddlewareProvider();
                    services.AddHelipadUploader(commonProperties.LauncherConfiguration, commonProperties.CashboxConfiguration);
                    services.AddSingleton<PosSystemApiProvider>();
                    services.AddHostedService(sp => sp.GetRequiredService<PosSystemApiProvider>());

                });

            using var host = builder.Build();

            try
            {
                var stopping = runServices.Lifetime.ApplicationLifetime.ApplicationStopping;

                await host.StartAsync(stopping);

                logger.StartedAllPackages();
                if (!WindowsServiceHelpers.IsWindowsService())
                {
                    logger.PressCtrlCToExit();
                }
                runServices.Lifetime.ServiceStartupCompleted();

                // This stops the hosted services once the shutdown is requested, so the host must not be stopped again afterwards.
                await host.WaitForShutdownAsync(stopping);
                return 0;
            }
            catch (Exception e)
            {
                logger.AnUnhandledExceptionOccurred(e);
                return 1;
            }
            finally
            {
                Log.CloseAndFlush();
            }
        }

        private static void StartupLogging(CommonProperties commonProperties, Microsoft.Extensions.Logging.ILogger logger)
        {
            logger.LauncherVersionInfo(Common.Constants.Version.CurrentVersion?.ToString());
            logger.OsInfo(Environment.OSVersion.VersionString, Environment.Is64BitOperatingSystem ? "64Bit" : "32Bit");
            if (OperatingSystem.IsWindows())
            {
                logger.AdminUserInfo(Runtime.IsAdministrator!.ToString()!);
            }
            logger.CwdInfo(Path.GetFullPath("./"));
            logger.CashboxIdInfo(commonProperties.LauncherConfiguration.CashboxId?.ToString() ?? string.Empty);
        }
    }
}
