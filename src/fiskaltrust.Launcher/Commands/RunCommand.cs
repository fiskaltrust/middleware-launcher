using System.CommandLine;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.ProcessHost;
using fiskaltrust.Launcher.Services;
using Serilog;
using ProtoBuf.Grpc.Server;
using fiskaltrust.Launcher.Download;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Launcher.Helpers;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using fiskaltrust.Launcher.Common.Extensions;
using Microsoft.Extensions.Logging;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using LoggerExtensions = fiskaltrust.Launcher.Common.Extensions.LoggerExtensions;


namespace fiskaltrust.Launcher.Commands
{
    public class RunCommand : CommonCommand
    {

        public Option<bool> UseOfflineOption { get; } = new("--use-offline");
        public Option<string?> ServiceFolderOption { get; } = new("--service-folder");
        public Option<string?> LauncherDataFolderOption { get; } = new("--launcher-data-folder");
        public Option<Uri?> ConfigurationUrlOption { get; } = new("--configuration-url");
        public Option<Uri?> PackagesUrlOption { get; } = new("--packages-url");
        public Option<string?> PackageCacheOption { get; } = new("--package-cache");
        public Option<Uri?> HelipadUrlOption { get; } = new("--helipad-url");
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
#if DEBUG
        public Option<string?> DebugPlebeiansOption { get; } = new("--debug-plebeians")
        {
            Description = "Comma-separated list of package names and/or package ids of plebeians to start with --debugging so they wait for a debugger to attach. Pass \"*\" to debug all plebeians. (DEBUG builds only)"
        };
#endif

        public RunCommand(string name = "run", bool addCliOnlyParameters = true) : base(name, addCliOnlyParameters)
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
#if DEBUG
            Options.Add(DebugPlebeiansOption);
#endif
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

        public RunOptions BindRunOptions(ParseResult parseResult) => new()
        {
#if DEBUG
            DebugPlebeians = parseResult.GetValue(DebugPlebeiansOption),
#endif
        };
    }

    public class RunOptions
    {
#if DEBUG
        public string? DebugPlebeians { get; set; }
#endif
    }

    public class RunServices
    {
        public RunServices(ILifetime lifetime, SelfUpdater selfUpdater, LauncherExecutablePath launcherExecutablePath)
        {
            Lifetime = lifetime;
            SelfUpdater = selfUpdater;
            LauncherExecutablePath = launcherExecutablePath;
        }

        public readonly ILifetime Lifetime;
        public readonly SelfUpdater SelfUpdater;
        public readonly LauncherExecutablePath LauncherExecutablePath;
    }

    public static class RunHandler
    {
        public static async Task<int> HandleAsync(CommonOptions commonOptions, CommonProperties commonProperties, RunOptions runOptions, RunServices runServices)
        {
            var logger = Serilog.Log.Logger.ToDotnetLogger();

#if DEBUG
            ProcessHostMonarch.DebugPlebeians = ProcessHostMonarch.ParseDebugPlebeians(runOptions.DebugPlebeians);
#endif

            var builder = WebApplication.CreateBuilder();

            builder.Host
                .UseSerilog()
                .ConfigureServices((_, services) =>
                {
                    services.Configure<Microsoft.Extensions.Hosting.HostOptions>(opts => opts.ShutdownTimeout = TimeSpan.FromSeconds(30));
                    services.AddSingleton(_ => commonProperties.LauncherConfiguration);
                    services.AddSingleton(_ => runServices.Lifetime);
                    services.AddSingleton(_ => commonProperties.CashboxConfiguration);
                    services.AddSingleton(_ => new Dictionary<Guid, IProcessHostMonarch>());
                    services.AddSingleton<PackageDownloader>();
                    services.AddHostedService<ProcessHostMonarcStartup>();
                    services.AddSingleton(_ => Log.Logger);
                    services.AddSingleton(_ => runServices.LauncherExecutablePath);
                });

            //Configure Kestrel for ProcessHostService
            if (OperatingSystem.IsWindows())
            {
                builder.WebHost.UseKestrel(serverOptions =>
                {
                    serverOptions.ListenNamedPipe(commonProperties.LauncherConfiguration.LauncherServiceUri!, listenOptions =>
                    {
                        listenOptions.Protocols = HttpProtocols.Http2;
                    });
                });
            }
            else
            {
                builder.WebHost.UseKestrel(serverOptions =>
                {
                    serverOptions.ListenUnixSocket(commonProperties.LauncherConfiguration.LauncherServiceUri!, listenOptions =>
                    {
                        listenOptions.Protocols = HttpProtocols.Http2;
                    });
                });
            }

            builder.Services.AddCodeFirstGrpc();

            var app = builder.Build();

            app.UseRouting();
#pragma warning disable ASP0014
            app.UseEndpoints(endpoints => endpoints.MapGrpcService<ProcessHostService>());
#pragma warning restore ASP0014

            await runServices.SelfUpdater.PrepareSelfUpdate(logger, commonProperties.LauncherConfiguration, app.Services.GetRequiredService<PackageDownloader>());

            try
            {
                await app.RunAsync(runServices.Lifetime.ApplicationLifetime.ApplicationStopping);

                await runServices.SelfUpdater.StartSelfUpdate(logger, commonProperties.LauncherConfiguration, commonOptions.LauncherConfigurationFile);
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

            return 0;
        }
    }
}
