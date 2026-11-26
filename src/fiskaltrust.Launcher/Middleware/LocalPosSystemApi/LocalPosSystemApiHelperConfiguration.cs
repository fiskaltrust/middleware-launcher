namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// Exactly what was set in the configuration of the LocalPosSystemApi helper (the helper's own entries, with the defaults of
    /// the launcher for everything it did not set), bound from the root of <c>IConfiguration</c>, plus the id of the helper; nothing is derived or validated here.
    /// Services should not consume this class, but <see cref="PosSystemApiCoreLocalOptions"/>, which is resolved from it by
    /// <see cref="PosSystemApiCoreLocalConfigureOptions"/>.
    /// </summary>
    public class LocalPosSystemApiHelperConfiguration
    {
        /// <summary>The id of the helper within the cashbox configuration. Not part of the dictionary, but set after binding by <see cref="LocalPosSystemApiServiceCollectionExtensions.AddLocalPosSystemApiOptions"/>.</summary>
        public Guid? HelperId { get; set; }
        public Guid? CashBoxId { get; set; }
        public string? AccessToken { get; set; }
        public string? Configuration { get; set; }
        public string? ServiceFolder { get; set; }
        public bool? Sandbox { get; set; }

        // Optional overrides of values that are otherwise derived from the cashbox configuration and the sandbox setting.
        public string? LocalPosSystemApiHelperUrl { get; set; }
        public Uri? PosSystemApiCloudUri { get; set; }
        public string? MessageBusUri { get; set; }
        public string? DatabasePath { get; set; }
    }
}
