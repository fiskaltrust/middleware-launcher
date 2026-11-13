namespace fiskaltrust.Launcher.Middleware
{
    public static class MiddlewareServiceCollectionExtensions
    {
        /// <summary>
        /// Registers the <see cref="MiddlewareProvider"/> as hosted service and as the <see cref="IMiddlewareClientProvider"/> of its queue.
        /// The host starts the hosted services one after the other in the order they are registered and does not start any
        /// further one if a start fails, so everything registered after this can rely on the middleware being started.
        /// The host constructs all hosted services before it starts the first one, though: consumers take the
        /// <see cref="IMiddlewareClientProvider"/> and read its <see cref="IMiddlewareClientProvider.Client"/> in their <c>StartAsync</c>.
        /// </summary>
        public static IServiceCollection AddMiddlewareProvider(this IServiceCollection services)
        {
            services.AddSingleton<MiddlewareProvider>();
            services.AddHostedService(sp => sp.GetRequiredService<MiddlewareProvider>());
            services.AddSingleton<IMiddlewareClientProvider>(sp => sp.GetRequiredService<MiddlewareProvider>());

            return services;
        }
    }
}
