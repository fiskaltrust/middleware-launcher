namespace fiskaltrust.Launcher.Middleware.Helipad
{
    /// <summary>
    /// Tunes how often the <see cref="HelipadUploader"/> uploads and how much it reads from the queue and uploads at once.
    /// Mirrors the settings of the Helipad helper; they are read from its configuration entry in the cashbox, if there is one.
    /// </summary>
    public class HelipadHelperConfiguration
    {
        public static readonly TimeSpan DefaultInterval = TimeSpan.FromMinutes(5);

        /// <summary>How often the data of the queue is uploaded. Configured in seconds with <c>interval</c>.</summary>
        public TimeSpan Interval { get; set; } = DefaultInterval;

        public int MaxReadCount { get; set; } = 10000;

        public int StartRecordCount { get; set; } = 1000;

        public int RecordCountJournalDE { get; set; } = 1;

        public int MaxJournalChunkSize { get; set; } = 1024 * 1024; // 1 MB

        public static HelipadHelperConfiguration FromDictionary(IDictionary<string, object>? configuration)
        {
            var result = new HelipadHelperConfiguration();
            if (configuration is null)
            {
                return result;
            }

            static int? GetPositiveInt(IDictionary<string, object> configuration, string key)
                => configuration.FirstOrDefault(entry => entry.Key.Equals(key, StringComparison.OrdinalIgnoreCase)).Value is { } value
                    && int.TryParse(value.ToString(), out var parsed)
                    && parsed > 0
                    ? parsed
                    : null;

            result.MaxJournalChunkSize = GetPositiveInt(configuration, "maxjournalchunksize") ?? result.MaxJournalChunkSize;
            result.Interval = GetPositiveInt(configuration, "interval") is { } seconds ? TimeSpan.FromSeconds(seconds) : result.Interval;
            result.MaxReadCount = GetPositiveInt(configuration, "maxrecordcount") ?? result.MaxReadCount;
            result.StartRecordCount = GetPositiveInt(configuration, "startrecordcount") ?? result.StartRecordCount;
            result.RecordCountJournalDE = GetPositiveInt(configuration, "recordcountjournalde") ?? result.RecordCountJournalDE;

            return result;
        }
    }
}
