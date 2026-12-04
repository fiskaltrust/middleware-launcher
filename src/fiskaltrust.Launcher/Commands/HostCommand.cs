using System.CommandLine;
using fiskaltrust.Launcher.ProcessHost;
using fiskaltrust.Launcher.Services;
using fiskaltrust.storage.serialization.V0;
using Serilog;
using fiskaltrust.Launcher.AssemblyLoading;
using fiskaltrust.Middleware.Abstractions;
using fiskaltrust.ifPOS.v1;
using fiskaltrust.ifPOS.v1.de;
using fiskaltrust.Launcher.Clients;
using fiskaltrust.Launcher.Logging;
using Grpc.Net.Client;
using ProtoBuf.Grpc.Client;
using fiskaltrust.Launcher.Download;
using fiskaltrust.Launcher.Constants;
using System.Diagnostics;
using fiskaltrust.Launcher.Common.Extensions;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.Launcher.Services.Interfaces;
using fiskaltrust.ifPOS.v1.it;
using fiskaltrust.Launcher.Helpers;
using Microsoft.Extensions.Logging;
using fiskaltrust.Launcher.Factories;
using fiskaltrust.ifPOS.v1.at;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using LoggerExtensions = fiskaltrust.Launcher.Common.Extensions.LoggerExtensions;

namespace fiskaltrust.Launcher.Commands
{
    public class HostCommand : Command
    {
        public Option<string> PlebeianConfigurationOption { get; } = new("--plebeian-configuration");
#if DEBUG
        public Option<bool> DebuggingOption { get; } = new("--debugging");
#endif
        public Option<string> LauncherConfigurationOption { get; } = new("--launcher-configuration");
        public Option<bool> NoProcessHostServiceOption { get; } = new("--no-process-host-service")
        {
            DefaultValueFactory = _ => false
        };

        public HostCommand() : base("host")
        {
            Options.Add(PlebeianConfigurationOption);
#if DEBUG
            Options.Add(DebuggingOption);
#endif
            Options.Add(LauncherConfigurationOption);
            Options.Add(NoProcessHostServiceOption);
        }

        public HostOptions BindHostOptions(ParseResult parseResult) => new(
            parseResult.GetValue(LauncherConfigurationOption)!,
            parseResult.GetValue(PlebeianConfigurationOption)!,
            parseResult.GetValue(NoProcessHostServiceOption)
#if DEBUG
            , parseResult.GetValue(DebuggingOption)
#endif
        );
    }

    public class HostOptions
    {
        public HostOptions(
            string launcherConfiguration,
            string plebeianConfiguration,
            bool noProcessHostService
#if DEBUG
            , bool debugging
#endif
        )
        {
            LauncherConfiguration = launcherConfiguration;
            PlebeianConfiguration = plebeianConfiguration;
            NoProcessHostService = noProcessHostService;
#if DEBUG
            Debugging = debugging;
#endif
        }

        public readonly string LauncherConfiguration;
        public readonly string PlebeianConfiguration;
        public readonly bool NoProcessHostService;
#if DEBUG
        public readonly bool Debugging;
#endif
    }

    public class HostServices
    {
        public HostServices(LauncherExecutablePath launcherExecutablePath, IHostApplicationLifetime lifetime)
        {
            CancellationToken = lifetime.ApplicationStopping;
            LauncherExecutablePath = launcherExecutablePath;
        }

        public CancellationToken CancellationToken { get; set; }
        public LauncherExecutablePath LauncherExecutablePath { get; set; }
    }

    public static class HostHandler
    {
        public static async Task<int> HandleAsync(HostOptions hostOptions, HostServices hostServices)
        {
#if DEBUG
            if (hostOptions.Debugging)
            {
                while (!Debugger.IsAttached)
                {
                    Thread.Sleep(100);
                }
            }
#endif

            var launcherConfiguration = LauncherConfiguration.Deserialize(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(hostOptions.LauncherConfiguration)));
            var plebeianConfiguration = PlebeianConfiguration.Deserialize(System.Text.Encoding.UTF8.GetString(Convert.FromBase64String(hostOptions.PlebeianConfiguration)));

            var cashboxConfiguration = CashBoxConfigurationExt.Deserialize(await File.ReadAllTextAsync(launcherConfiguration.CashboxConfigurationFile!));
            cashboxConfiguration.Decrypt(launcherConfiguration, await CommonHandler.LoadCurve(launcherConfiguration));

            var packageConfiguration = (plebeianConfiguration.PackageType switch
            {
                PackageType.Queue => cashboxConfiguration.ftQueues,
                PackageType.SCU => cashboxConfiguration.ftSignaturCreationDevices,
                PackageType.Helper => cashboxConfiguration.helpers,
                _ => throw new Exception($"Unknown PackageType {plebeianConfiguration.PackageType}")
            }).First(p => p.Id == plebeianConfiguration.PackageId);

            packageConfiguration.Configuration = ProcessPackageConfiguration(packageConfiguration.Configuration, launcherConfiguration, cashboxConfiguration);

            IProcessHostService? processHostService = null;
            if (!hostOptions.NoProcessHostService)
            {
                var handler = new SocketsHttpHandler { ConnectCallback = new IpcConnectionFactory(launcherConfiguration).ConnectAsync };
                processHostService = GrpcChannel.ForAddress("http://localhost", new GrpcChannelOptions { HttpHandler = handler }).CreateGrpcService<IProcessHostService>();
            }

            Log.Logger = new LoggerConfiguration()
                .AddLoggingConfiguration(launcherConfiguration)
                .WriteTo.GrpcSink(packageConfiguration, processHostService)
                .CreateLogger();

            var logger = Serilog.Log.Logger.ToDotnetLogger();

            System.Text.Encoding.RegisterProvider(new LauncherEncodingProvider());

            var builder = Host.CreateDefaultBuilder()
                .UseSerilog()
                .ConfigureServices(services =>
                {
                    services.AddSingleton(_ => launcherConfiguration);
                    services.AddSingleton(_ => packageConfiguration);
                    services.AddSingleton(_ => plebeianConfiguration);

                    services.Configure<Microsoft.Extensions.Hosting.HostOptions>(opts =>
                    {
                        opts.ShutdownTimeout = TimeSpan.FromSeconds(30);
                    });

                    var pluginLoader = new PluginLoader();
                    services.AddSingleton(_ => pluginLoader);

                    if (processHostService is not null)
                    {
                        services.AddSingleton(_ => processHostService);
                    }

                    services.AddSingleton<HostingService>();
                    services.AddHostedService<ProcessHostPlebeian>();

                    services.AddSingleton<IClientFactory<IDESSCD>, DESSCDClientFactory>();
                    services.AddSingleton<IClientFactory<IITSSCD>, ITSSCDClientFactory>();
                    services.AddSingleton<IClientFactory<IATSSCD>, ATSSCDClientFactory>();
                    services.AddSingleton<IClientFactory<IPOS>, POSClientFactory>();

                    using var downloader = new PackageDownloader(services.BuildServiceProvider().GetRequiredService<ILogger<PackageDownloader>>(), launcherConfiguration, hostServices.LauncherExecutablePath);

                    try
                    {
                        var bootstrapper = pluginLoader
                            .LoadComponent<IMiddlewareBootstrapper>(
                                downloader.GetPackagePath(packageConfiguration),
                                [
                                    typeof(IMiddlewareBootstrapper),
                                    typeof(IPOS),
                                    typeof(IDESSCD),
                                    typeof(IITSSCD),
                                    typeof(IATSSCD),
                                    typeof(IClientFactory<IPOS>),
                                    typeof(IClientFactory<IDESSCD>),
                                    typeof(IClientFactory<IITSSCD>),
                                    typeof(IClientFactory<IATSSCD>),
                                    typeof(JournalRequest),
                                    typeof(JournalResponse),
                                    typeof(IHelper),
                                    typeof(IServiceCollection),
                                    typeof(ILogger),
                                    typeof(ILoggerFactory),
                                    typeof(ILogger<>)
                                ]);
                        bootstrapper.Id = packageConfiguration.Id;
                        bootstrapper.Configuration = packageConfiguration.Configuration.ToDictionary(c => c.Key, c => (object?)c.Value.ToString());

                        bootstrapper.ConfigureServices(services);

                        services.AddSingleton(_ => bootstrapper);
                    }
                    catch (Exception e)
                    {
                        logger.CouldNotLoadMiddlewareBootstrapper(e, nameof(IMiddlewareBootstrapper));
                        throw;
                    } // Will also be detected and logged properly later
                });

            try
            {
                var app = builder.Build();
                await app.RunAsync(hostServices.CancellationToken);
            }
            catch (Exception e)
            {
                logger.AnUnhandledExceptionOccurred(e);
                throw;
            }
            finally
            {
                Log.CloseAndFlush();
            }

            return 0;
        }


        private static Dictionary<string, object> ProcessPackageConfiguration(Dictionary<string, object> configuration, LauncherConfiguration launcherConfiguration, ftCashBoxConfiguration cashboxConfiguration)
        {
            var defaults = new Dictionary<string, object>
            {
                { "cashboxid", launcherConfiguration.CashboxId! },
                { "accesstoken", launcherConfiguration.AccessToken! },
                { "useoffline", launcherConfiguration.UseOffline!.Value },
                { "sandbox", launcherConfiguration.Sandbox! },
                { "configuration", cashboxConfiguration.Serialize() },
                { "servicefolder", Path.Combine(launcherConfiguration.ServiceFolder!, "service") },
                { "launcherversion", ThisAssembly.AssemblyInformationalVersion},
            };

            if (launcherConfiguration.Proxy is not null)
            {
                defaults.Add("proxy", launcherConfiguration.Proxy!);
            }

            foreach (var entry in defaults)
            {
                if (!configuration.ContainsKey(entry.Key))
                {
                    configuration.Add(entry.Key, entry.Value);
                }
            }

            foreach (var entry in configuration.Where(entry => entry.Key.ToLower() == "connectionstring"))
            {
                configuration[entry.Key] = $"raw:{entry.Value}";
            }

            return configuration;
        }
    }
}
