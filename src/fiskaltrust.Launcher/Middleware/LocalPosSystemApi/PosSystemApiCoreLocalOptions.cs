using System.ComponentModel.DataAnnotations;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// The resolved settings consumed by the local PosSystem API. Not bound from configuration, but built from
    /// <see cref="LocalPosSystemApiHelperConfiguration"/> by <see cref="PosSystemApiCoreLocalConfigureOptions"/>.
    /// </summary>
    public class PosSystemApiCoreLocalOptions
    {
        [Required]
        public Guid? CashBoxId { get; set; }
        [Required(AllowEmptyStrings = false)]
        public string AccessToken { get; set; } = null!;

        /// <summary>The serialized configuration of the cashbox.</summary>
        [Required(AllowEmptyStrings = false)]
        public string Configuration { get; set; } = null!;

        [Required]
        public bool? Sandbox { get; set; }
        [Required(AllowEmptyStrings = false)]
        public string MessageBusUri { get; set; } = null!;

        /// <summary>The address the local PosSystem API listens on.</summary>
        [Required(AllowEmptyStrings = false)]
        public string LocalPosSystemApiHelperUrl { get; set; } = null!;
        [Required]
        public Uri PosSystemApiCloudUri { get; set; } = null!;
        [Required(AllowEmptyStrings = false)]
        public string DatabasePath { get; set; } = null!;
    }
}
