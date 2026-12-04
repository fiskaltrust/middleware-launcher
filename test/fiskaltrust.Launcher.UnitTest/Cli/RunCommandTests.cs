using fiskaltrust.Launcher.Commands;
using fiskaltrust.Launcher.Common.Constants;
using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Cli
{
    /// <summary>
    /// Describes how the command line of <c>launcher run</c> turns into a <see cref="Common.Configuration.LauncherConfiguration"/>.
    /// The other commands that accept the same options (install, uninstall, doctor) share this behaviour.
    /// </summary>
    public class RunCommandTests
    {
        private const string CashboxId = "2f9a1c3e-7a63-4a43-9a64-6f1d2f0f5b11";

        private readonly LauncherCli _launcher = new();

        [Fact]
        public async Task Without_options_nothing_is_configured_and_default_files_are_used()
        {
            var result = await _launcher.InvokeAsync("run");

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().BeEmpty();
            result.LauncherConfigurationFile.Should().Be(Paths.LauncherConfigurationFileName);
            result.LegacyConfigurationFile.Should().Be(Paths.LegacyConfigurationFileName);
        }

        public static TheoryData<string, string, string, string> ValueOptions => new()
        {
            // option                             value                          key in the configuration file    expected value
            { "--cashbox-id",                     CashboxId,                     "cashboxId",                     CashboxId },
            { "--access-token",                   "secret-token",                "accessToken",                   "secret-token" },
            { "--log-level",                      "Debug",                       "logLevel",                      "Debug" },
            { "--log-level",                      "debug",                       "logLevel",                      "Debug" },
            { "--download-timeout-sec",           "30",                          "downloadTimeoutSec",            "30" },
            { "--download-retry",                 "3",                           "downloadRetry",                 "3" },
            { "--processhost-ping-period-sec",    "15",                          "processHostPingPeriodSec",      "15" },
            { "--proxy",                          "http://proxy:8080",           "proxy",                         "http://proxy:8080" },
            { "--configuration-url",              "https://config.example/api/", "configurationUrl",              "https://config.example/api/" },
            { "--packages-url",                   "https://packages.example/x/", "packagesUrl",                   "https://packages.example/x/" },
            { "--helipad-url",                    "https://helipad.example/x/",  "helipadUrl",                    "https://helipad.example/x/" },
            { "--tls-certificate-base64",         "AAECAw==",                    "tlsCertificateBase64",          "AAECAw==" },
            { "--tls-certificate-password",       "p4ssw0rd",                    "tlsCertificatePassword",        "p4ssw0rd" },
        };

        [Theory]
        [MemberData(nameof(ValueOptions))]
        public async Task Option_with_a_value_sets_the_matching_configuration_property(string option, string value, string key, string expected)
        {
            var result = await _launcher.InvokeAsync("run", option, value);

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { [key] = expected });
        }

        public static TheoryData<string, string> PathOptions => new()
        {
            { "--service-folder", "serviceFolder" },
            { "--launcher-data-folder", "launcherDataFolder" },
            { "--log-folder", "logFolder" },
            { "--package-cache", "packageCache" },
            { "--cashbox-configuration-file", "cashboxConfigurationFile" },
            { "--tls-certificate-path", "tlsCertificatePath" },
        };

        [Theory]
        [MemberData(nameof(PathOptions))]
        public async Task Path_options_are_made_absolute(string option, string key)
        {
            var result = await _launcher.InvokeAsync("run", option, Path.Combine("some", "path"));

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { [key] = Path.GetFullPath(Path.Combine("some", "path")) });
        }

        [Theory]
        [InlineData("--sandbox", "sandbox")]
        [InlineData("--use-offline", "useOffline")]
        [InlineData("--ssl-validation", "sslValidation")]
        [InlineData("--use-http-sys-binding", "useHttpSysBinding")]
        [InlineData("--use-legacy-data-protection", "useLegacyDataProtection")]
        public async Task Flag_without_a_value_is_true(string flag, string key)
        {
            var result = await _launcher.InvokeAsync("run", flag);

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { [key] = "true" });
        }

        [Theory]
        [InlineData("--sandbox", "sandbox", "true")]
        [InlineData("--sandbox", "sandbox", "false")]
        [InlineData("--ssl-validation", "sslValidation", "false")]
        [InlineData("--use-offline", "useOffline", "false")]
        public async Task Flag_with_an_explicit_value_uses_that_value(string flag, string key, string value)
        {
            var result = await _launcher.InvokeAsync("run", flag, value);

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { [key] = value });
        }

        [Fact]
        public async Task Flags_that_are_not_passed_do_not_overwrite_the_configuration_file()
        {
            // The configuration file may contain e.g. `"sandbox": true`. That only survives merging the command line
            // over the file if an omitted flag is "not set" instead of "false".
            var result = await _launcher.InvokeAsync("run", "--cashbox-id", CashboxId);

            result.ConfiguredProperties.Keys.Should().BeEquivalentTo("cashboxId");
        }

        [Theory]
        [InlineData("-v")]
        [InlineData("--verbosity")]
        [InlineData("--log-level")]
        public async Task Log_level_can_be_set_with_all_its_aliases(string alias)
        {
            var result = await _launcher.InvokeAsync("run", alias, "Trace");

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { ["logLevel"] = "Trace" });
        }

        [Theory]
        [InlineData("--cashbox-id=" + CashboxId)]
        [InlineData("--cashbox-id:" + CashboxId)]
        public async Task Value_can_be_attached_to_the_option(string argument)
        {
            var result = await _launcher.InvokeAsync("run", argument);

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { ["cashboxId"] = CashboxId });
        }

        [Fact]
        public async Task Many_options_can_be_combined()
        {
            var result = await _launcher.InvokeAsync(
                "run",
                "--cashbox-id", CashboxId,
                "--access-token", "secret-token",
                "--sandbox",
                "--download-retry", "5",
                "--use-offline", "false");

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string>
            {
                ["cashboxId"] = CashboxId,
                ["accessToken"] = "secret-token",
                ["sandbox"] = "true",
                ["downloadRetry"] = "5",
                ["useOffline"] = "false",
            });
        }

        [Fact]
        public async Task A_repeated_option_is_rejected()
        {
            var result = await _launcher.InvokeAsync("run", "--access-token", "first", "--access-token", "second");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Configuration_files_can_be_selected()
        {
            var result = await _launcher.InvokeAsync("run",
                "--launcher-configuration-file", "my-launcher.json",
                "--legacy-configuration-file", "my-legacy.config");

            result.ShouldHaveRun("run");
            result.LauncherConfigurationFile.Should().Be("my-launcher.json");
            result.LegacyConfigurationFile.Should().Be("my-legacy.config");
            result.ConfiguredProperties.Should().BeEmpty("the files are read by the launcher, they are not part of its configuration");
        }

        [Theory]
        [InlineData("--cashbox-id", "not-a-guid")]
        [InlineData("--download-retry", "many")]
        [InlineData("--download-timeout-sec", "1.5")]
        [InlineData("--processhost-ping-period-sec", "soon")]
        [InlineData("--log-level", "loud")]
        [InlineData("--sandbox", "maybe")]
        public async Task Invalid_values_are_rejected(string option, string value)
        {
            var result = await _launcher.InvokeAsync("run", option, value);

            result.ShouldBeRejected();
        }

        [Theory]
        [InlineData("--access-token")]
        [InlineData("--cashbox-id")]
        [InlineData("--download-retry")]
        public async Task Option_without_a_value_is_rejected(string option)
        {
            var result = await _launcher.InvokeAsync("run", option);

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Unknown_option_is_rejected()
        {
            var result = await _launcher.InvokeAsync("run", "--bogus-option", "1");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Unexpected_positional_argument_is_rejected()
        {
            var result = await _launcher.InvokeAsync("run", "unexpected");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Option_names_are_case_sensitive()
        {
            var result = await _launcher.InvokeAsync("run", "--Sandbox");

            result.ShouldBeRejected();
        }

        [Theory]
        [InlineData("--service-name")]          // install / uninstall
        [InlineData("--launcher-configuration")] // doctor / host
        [InlineData("--launcher-service-uri")]   // doctor
        public async Task Options_of_other_commands_are_rejected(string option)
        {
            var result = await _launcher.InvokeAsync("run", option, "x");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Launcher_port_option_was_removed_and_is_rejected()
        {
            // Intentional change: the option existed but was never read.
            var result = await _launcher.InvokeAsync("run", "--launcher-port", "1234");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Arguments_after_the_double_dash_are_not_parsed_and_passed_on_as_sub_arguments()
        {
            var result = await _launcher.InvokeAsync("run", "--sandbox", "--", "--bogus-option", "value");

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { ["sandbox"] = "true" });
            result.SubArguments.Should().Equal("--bogus-option", "value");
        }
    }
}
