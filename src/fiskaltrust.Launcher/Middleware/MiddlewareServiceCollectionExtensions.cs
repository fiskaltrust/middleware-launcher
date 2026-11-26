using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.storage.serialization.V0;

namespace fiskaltrust.Launcher.Middleware
{
    public static class MiddlewareServiceCollectionExtensions
    {
        /// <summary>
        /// Registers the <see cref="ScuProvider"/> and the <see cref="MiddlewareProvider"/> as hosted services, the latter also as the
        /// <see cref="IMiddlewareClientProvider"/> of its queue. The host starts the hosted services one after the other in the order they are
        /// registered and does not start any further one if a start fails, so the SCUs are started before the queue, and everything
        /// registered after this can rely on the middleware being started.
        /// The host constructs all hosted services before it starts the first one, though: consumers take the
        /// <see cref="IMiddlewareClientProvider"/> and read its <see cref="IMiddlewareClientProvider.Client"/> in their <c>StartAsync</c>.
        /// </summary>
        public static IServiceCollection AddMiddlewareProvider(this IServiceCollection services)
        {
            // Serialized when the first hosted service is constructed, so that all packages get the configuration as it was downloaded.
            services.AddSingleton(sp => new PackageServiceProviderFactory(sp.GetRequiredService<LauncherConfiguration>(), sp.GetRequiredService<ftCashBoxConfiguration>().Serialize()));

            services.AddSingleton<ScuProvider>();
            services.AddHostedService(sp => sp.GetRequiredService<ScuProvider>());

            services.AddSingleton<MiddlewareProvider>();
            services.AddHostedService(sp => sp.GetRequiredService<MiddlewareProvider>());
            services.AddSingleton<IMiddlewareClientProvider>(sp => sp.GetRequiredService<MiddlewareProvider>());

            return services;
        }
    }
}
