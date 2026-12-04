using System.Diagnostics;
using System.Reflection;
using System.Text.Json;
using fiskaltrust.Api.PosSystem.Core;
using fiskaltrust.Api.PosSystem.Core.InStoreApp;
using fiskaltrust.Api.PosSystem.Core.Interfaces;
using fiskaltrust.Api.PosSystem.Core.Models;
using fiskaltrust.Api.PosSystem.Local;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Common.Extensions;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.storage.serialization.V0;
using Microsoft.Extensions.Options;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// Serves the local PosSystem API on the web server of the launcher: <see cref="AddLocalPosSystemApi"/> registers it, <see cref="UseLocalPosSystemApi"/> serves it from the built application.
    /// The web server is the last hosted service, so the queue is started before the first request, and its client is read from the
    /// <see cref="IMiddlewareClientProvider"/> when it is first needed.
    /// </summary>
    public static class LocalPosSystemApiExtensions
    {
        private const string CorsPolicy = "AllowSpecificOrigin";

        /// <summary>
        /// Needs the <c>LauncherConfiguration</c>, the <c>ftCashBoxConfiguration</c>, the <see cref="PackageServiceProviderFactory"/> and the
        /// <see cref="IMiddlewareClientProvider"/> to be registered (see <c>AddMiddlewareProvider</c>).
        /// </summary>
        public static IServiceCollection AddLocalPosSystemApi(this IServiceCollection services)
        {
            // The configuration of the helper, with the defaults of the launcher, is bound from a configuration of its own so that it does not end up in the configuration of the host.
            services.AddOptions<LocalPosSystemApiHelperConfiguration>()
                .Configure<ftCashBoxConfiguration, PackageServiceProviderFactory>((configuration, cashBox, packages) =>
                {
                    var helper = GetHelper(cashBox);
                    new ConfigurationBuilder()
                        .AddInMemoryCollection(packages.ProcessConfiguration(helper).Select(entry => new KeyValuePair<string, string?>(entry.Key, entry.Value?.ToString())))
                        .Build()
                        .Bind(configuration);
                    configuration.HelperId = helper.Id;
                });
            services.AddOptions<PosSystemApiCoreLocalOptions>()
                .ValidateDataAnnotations()
                .ValidateOnStart();
            services.ConfigureOptions<PosSystemApiCoreLocalConfigureOptions>();
            services.AddOptions<PosSystemApiCoreOptions>()
                .Configure<IOptions<PosSystemApiCoreLocalOptions>>((options, local) =>
                {
                    options.Sandbox = local.Value.Sandbox;
                    options.LauncherEnvironment = LauncherEnvironments.Local;
                    options.MessageBusUri = local.Value.MessageBusUri;
                })
                .ValidateDataAnnotations()
                .ValidateOnStart();

            services.AddProblemDetails();
            services.AddHttpClient<CloudClient>().AddTypedClient((httpClient, sp) => new CloudClient(httpClient, sp.GetRequiredService<IOptions<PosSystemApiCoreLocalOptions>>().Value.PosSystemApiCloudUri.ToString()));
            services.AddCors(options => options.AddPolicy(CorsPolicy, policy => policy.AllowAnyOrigin().AllowAnyHeader().AllowAnyMethod()));

            // The core and what it needs from the host.
            services.AddPosSystemApiCoreForLocal();
            services.AddSingleton<IMiddlewareConfigurationService, LocalMiddlewareConfigurationService>();
            services.AddSingleton(sp => sp.GetRequiredService<IMiddlewareClientProvider>().Client);
            services.AddScoped<IInStoreAppService, InStoreAppService>();
            services.AddSingleton<IStorageFactory>(sp =>
            {
                var databasePath = sp.GetRequiredService<IOptions<PosSystemApiCoreLocalOptions>>().Value.DatabasePath;
                Directory.CreateDirectory(System.IO.Path.GetDirectoryName(databasePath)!);
                return new StorageFactory(sp.GetRequiredService<ILoggerFactory>(), databasePath);
            });

            return services;
        }

        /// <summary>Serves the API on the address of its helper. The application is dedicated to the API, so its pipeline is configured for it.</summary>
        public static WebApplication UseLocalPosSystemApi(this WebApplication app)
        {
            var helperUri = new Uri(app.Services.GetRequiredService<IOptions<PosSystemApiCoreLocalOptions>>().Value.LocalPosSystemApiHelperUrl);
            app.Urls.Add($"{helperUri.Scheme}://{helperUri.Host}:{helperUri.Port}");
            app.UseCors(CorsPolicy);

            if (app.Environment.IsDevelopment())
            {
                app.UseDeveloperExceptionPage();
            }
            else
            {
                app.UseExceptionHandler();
            }

            if (!string.IsNullOrWhiteSpace(helperUri.AbsolutePath) && helperUri.AbsolutePath != "/")
            {
                app.UsePathBase(helperUri.AbsolutePath);
            }

            app.MapGet("/version", () => JsonSerializer.Serialize(new[]
            {
                Assembly.GetExecutingAssembly().GetName().Name!,
                Common.Constants.Version.CurrentVersion?.ToString() ?? FileVersionInfo.GetVersionInfo(Assembly.GetExecutingAssembly().Location).ProductVersion!,
                "[api:v0, api:v2]"
            }));

            app.MapPosSystemApi();

            // Everything else is served by the cloud.
            foreach (var name in new[] { "issue", "cart", "order" })
            {
                app.Map($"v2/{name}/{{**path}}", Forward);
                app.Map($"v2/{name}Request", Forward);
                app.Map($"v2/{name}Response", Forward);
                app.Map($"v2/Peek{name}RequestState", Forward);
            }

            var logger = app.Services.GetRequiredService<ILoggerFactory>().CreateLogger(typeof(LocalPosSystemApiExtensions));
            app.Lifetime.ApplicationStarted.Register(() => logger.LocalPosSystemApiRunning(helperUri));

            return app;
        }

        private static Task<IResult> Forward(HttpContext context, CloudClient cloudClient) => cloudClient.ForwardAsync(context);

        private static PackageConfiguration GetHelper(ftCashBoxConfiguration cashBoxConfiguration)
        {
            var helpers = cashBoxConfiguration.helpers?.Where(h => h.Package == MiddlewareProvider.LocalPosSystemApiHelper).ToList() ?? [];
            return helpers.Count switch
            {
                1 => helpers[0],
                0 => throw new InvalidOperationException($"The cashbox contains no {MiddlewareProvider.LocalPosSystemApiHelper} helper, which defines where the PosSystem API is served. Add it to the cashbox."),
                _ => throw new InvalidOperationException($"Multiple {MiddlewareProvider.LocalPosSystemApiHelper} helpers found in the cashbox. Only one helper per cashbox is allowed."),
            };
        }
    }
}
