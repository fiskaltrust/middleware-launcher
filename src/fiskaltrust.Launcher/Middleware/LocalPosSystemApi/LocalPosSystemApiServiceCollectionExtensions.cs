using fiskaltrust.Api.PosSystem.Core.Models;
using Microsoft.Extensions.Options;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    public static class LocalPosSystemApiServiceCollectionExtensions
    {
        /// <summary>
        /// Registers the settings of the local PosSystem API. The root of the <c>IConfiguration</c> has to contain the configuration of the helper
        /// (see <see cref="PackageServiceProviderFactory.ProcessConfiguration"/>). The options of the PosSystem API core are filled from the resolved local options.
        /// </summary>
        public static IServiceCollection AddLocalPosSystemApiOptions(this IServiceCollection services, Guid helperId)
        {
            services.AddOptions<LocalPosSystemApiHelperConfiguration>()
                .BindConfiguration(string.Empty)
                .Configure(configuration => configuration.HelperId = helperId);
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

            return services;
        }
    }
}
