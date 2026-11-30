using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.storage.serialization.V0;

namespace fiskaltrust.Launcher.Middleware.Helipad
{
    public static class HelipadServiceCollectionExtensions
    {
        /// <summary>
        /// Registers the <see cref="HelipadUploader"/> as hosted service, unless the launcher is offline. It reads from the queue
        /// through the <see cref="IMiddlewareClientProvider"/> registered by <c>AddMiddlewareProvider</c>, which has to be registered before it
        /// (the host starts the hosted services in the order they are registered), and takes its settings from the Helipad
        /// helper entry of the cashbox configuration (if there is one). Returns whether the uploader was registered.
        /// </summary>
        public static bool AddHelipadUploader(this IServiceCollection services, LauncherConfiguration launcherConfiguration, ftCashBoxConfiguration cashBoxConfiguration)
        {
            if (launcherConfiguration.UseOffline == true)
            {
                return false;
            }

            var queueId = cashBoxConfiguration.ftQueues.Length == 1
                ? cashBoxConfiguration.ftQueues[0].Id
                : throw new ArgumentException("The monolithic launcher supports exactly one queue per cashbox.");

            services.AddHttpClient();
            services.AddSingleton<IHelipadService>(sp =>
            {
                var httpClient = sp.GetRequiredService<IHttpClientFactory>().CreateClient();
                httpClient.Timeout = TimeSpan.FromMinutes(5);

                return new HelipadService(
                    httpClient,
                    launcherConfiguration.HelipadUrl!,
                    launcherConfiguration.CashboxId!.Value,
                    launcherConfiguration.AccessToken!,
                    queueId);
            });

            services.AddSingleton(sp => new HelipadUploader(
                sp.GetRequiredService<IMiddlewareClientProvider>(),
                sp.GetRequiredService<IHelipadService>(),
                HelipadHelperConfiguration.FromDictionary(cashBoxConfiguration.helpers?.FirstOrDefault(h => h.Package == MiddlewareProvider.HelipadHelper)?.Configuration),
                launcherConfiguration,
                PackageLogging.CreateFactory(MiddlewareProvider.HelipadHelper).CreateLogger<HelipadUploader>()));
            services.AddHostedService(sp => sp.GetRequiredService<HelipadUploader>());

            return true;
        }
    }
}
