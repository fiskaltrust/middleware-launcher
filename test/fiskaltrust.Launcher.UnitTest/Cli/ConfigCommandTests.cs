using fiskaltrust.Launcher.Commands;
using fiskaltrust.Launcher.Common.Constants;
using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Cli
{
    // `launcher config set|get`
    //
    // Options placed before `set`/`get` tell the launcher which files to use.
    // Options placed after `set`/`get` are the properties to set or get.

    public class ConfigSetCommandTests
    {
        private const string CashboxId = "2f9a1c3e-7a63-4a43-9a64-6f1d2f0f5b11";

        private readonly LauncherCli _launcher = new();

        [Fact]
        public async Task Sets_the_given_properties_in_the_default_file()
        {
            var result = await _launcher.InvokeAsync("config", "set", "--cashbox-id", CashboxId, "--access-token", "secret-token", "--sandbox");

            result.ShouldHaveRun("config set");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string>
            {
                ["cashboxId"] = CashboxId,
                ["accessToken"] = "secret-token",
                ["sandbox"] = "true",
            });
            result.OptionsAs<ConfigSetOptions>().LauncherConfigurationFile.Should().Be(Paths.LauncherConfigurationFileName);
        }

        [Fact]
        public async Task Accepts_the_same_properties_as_run_and_the_launcher_version()
        {
            var result = await _launcher.InvokeAsync("config", "set",
                "--download-retry", "3",
                "--use-offline", "false",
                "--log-level", "Warning",
                "--launcher-version", ">=2.0.0");

            result.ShouldHaveRun("config set");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string>
            {
                ["downloadRetry"] = "3",
                ["useOffline"] = "false",
                ["logLevel"] = "Warning",
                ["launcherVersion"] = ">=2.0.0",
            });
        }

        [Fact]
        public async Task Invalid_launcher_version_is_rejected()
        {
            var result = await _launcher.InvokeAsync("config", "set", "--launcher-version", "not a version");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Options_before_set_select_the_file_to_change()
        {
            var result = await _launcher.InvokeAsync("config",
                "--launcher-configuration-file", "my-launcher.json",
                "set", "--access-token", "secret-token");

            result.ShouldHaveRun("config set");
            result.OptionsAs<ConfigSetOptions>().LauncherConfigurationFile.Should().Be("my-launcher.json");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { ["accessToken"] = "secret-token" });
        }

        [Fact]
        public async Task File_option_after_set_is_rejected()
        {
            var result = await _launcher.InvokeAsync("config", "set", "--access-token", "secret-token", "--launcher-configuration-file", "my-launcher.json");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Unknown_option_is_rejected()
        {
            var result = await _launcher.InvokeAsync("config", "set", "--bogus-option", "1");

            result.ShouldBeRejected();
        }
    }

    public class ConfigGetCommandTests
    {
        private readonly LauncherCli _launcher = new();

        [Fact]
        public async Task Reads_the_default_files()
        {
            var result = await _launcher.InvokeAsync("config", "get");

            result.ShouldHaveRun("config get");
            var options = result.OptionsAs<ConfigGetOptions>();
            options.LauncherConfigurationFile.Should().Be(Paths.LauncherConfigurationFileName);
            options.LegacyConfigurationFile.Should().Be(Paths.LegacyConfigurationFileName);
            options.AccessToken.Should().BeNull();
            options.CashBoxConfigurationFile.Should().BeNull();
        }

        [Fact]
        public async Task Options_before_get_select_the_files_to_read()
        {
            var result = await _launcher.InvokeAsync("config",
                "--launcher-configuration-file", "my-launcher.json",
                "--legacy-configuration-file", "my-legacy.config",
                "get");

            result.ShouldHaveRun("config get");
            var options = result.OptionsAs<ConfigGetOptions>();
            options.LauncherConfigurationFile.Should().Be("my-launcher.json");
            options.LegacyConfigurationFile.Should().Be("my-legacy.config");
        }

        [Fact]
        public async Task Options_after_get_say_what_to_decrypt_and_read()
        {
            var result = await _launcher.InvokeAsync("config", "get",
                "--access-token", "secret-token",
                "--cashbox-configuration-file", "cashbox.json");

            result.ShouldHaveRun("config get");
            var options = result.OptionsAs<ConfigGetOptions>();
            options.AccessToken.Should().Be("secret-token");
            options.CashBoxConfigurationFile.Should().Be("cashbox.json");
        }

        [Fact]
        public async Task File_options_after_get_are_rejected()
        {
            var result = await _launcher.InvokeAsync("config", "get", "--launcher-configuration-file", "my-launcher.json");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Properties_that_can_only_be_set_are_rejected()
        {
            var result = await _launcher.InvokeAsync("config", "get", "--sandbox");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Unknown_option_is_rejected()
        {
            var result = await _launcher.InvokeAsync("config", "get", "--bogus-option", "1");

            result.ShouldBeRejected();
        }
    }
}
