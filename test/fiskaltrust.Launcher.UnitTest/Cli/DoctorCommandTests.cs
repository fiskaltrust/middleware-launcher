using fiskaltrust.Launcher.Common.Constants;
using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Cli
{
    /// <summary>
    /// <c>launcher doctor</c> is started by the LauncherUpdater after a self update, with the whole launcher
    /// configuration as options. It is therefore the one command that is lenient about options it does not know.
    /// </summary>
    public class DoctorCommandTests
    {
        private const string CashboxId = "2f9a1c3e-7a63-4a43-9a64-6f1d2f0f5b11";

        private readonly LauncherCli _launcher = new();

        [Fact]
        public async Task Accepts_the_same_options_as_run()
        {
            var result = await _launcher.InvokeAsync("doctor",
                "--cashbox-id", CashboxId,
                "--access-token", "secret-token",
                "--sandbox",
                "--launcher-configuration-file", "my-launcher.json");

            result.ShouldHaveRun("doctor");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string>
            {
                ["cashboxId"] = CashboxId,
                ["accessToken"] = "secret-token",
                ["sandbox"] = "true",
            });
            result.LauncherConfigurationFile.Should().Be("my-launcher.json");
            result.LegacyConfigurationFile.Should().Be(Paths.LegacyConfigurationFileName);
        }

        [Fact]
        public async Task Accepts_the_command_line_that_the_updater_generates()
        {
            // doctor --launcher-configuration "<file>" + every set property of the configuration as `--kebab-case "value"`.
            // Note that booleans are written by the updater as "True"/"False".
            var result = await _launcher.InvokeAsync("doctor",
                "--launcher-configuration", "launcher.configuration.json",
                "--cashbox-id", CashboxId,
                "--access-token", "secret-token",
                "--launcher-service-uri", "/tmp/fiskaltrust.sock",
                "--sandbox", "True",
                "--use-offline", "False",
                "--log-level", "Information",
                "--download-retry", "2",
                "--use-monolithic-launcher", "False",
                "--launcher-version", ">=2.0.0");

            result.ShouldHaveRun("doctor");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string>
            {
                ["cashboxId"] = CashboxId,
                ["accessToken"] = "secret-token",
                ["sandbox"] = "true",
                ["useOffline"] = "false",
                ["logLevel"] = "Information",
                ["downloadRetry"] = "2",
            }, "options that only exist for the updater's sake are accepted but not part of the configuration");
        }

        [Fact]
        public async Task Unknown_options_are_tolerated()
        {
            var result = await _launcher.InvokeAsync("doctor", "--bogus-option", "1", "--cashbox-id", CashboxId);

            result.ShouldHaveRun("doctor");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { ["cashboxId"] = CashboxId });
        }

        [Fact]
        public async Task Invalid_values_of_known_options_are_still_rejected()
        {
            var result = await _launcher.InvokeAsync("doctor", "--cashbox-id", "not-a-guid");

            result.ShouldBeRejected();
        }
    }
}
