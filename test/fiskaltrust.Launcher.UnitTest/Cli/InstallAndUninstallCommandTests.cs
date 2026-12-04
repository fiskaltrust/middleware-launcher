using fiskaltrust.Launcher.Commands;
using fiskaltrust.Launcher.Common.Constants;
using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Cli
{
    public class InstallCommandTests
    {
        private const string CashboxId = "2f9a1c3e-7a63-4a43-9a64-6f1d2f0f5b11";

        private readonly LauncherCli _launcher = new();

        [Fact]
        public async Task Without_options_nothing_is_set()
        {
            var result = await _launcher.InvokeAsync("install");

            result.ShouldHaveRun("install");
            var options = result.OptionsAs<InstallOptions>();
            options.ServiceName.Should().BeNull();
            options.ServiceDisplayName.Should().BeNull();
            options.ServiceDescription.Should().BeNull();
            options.DelayedStart.Should().BeFalse();
            result.ConfiguredProperties.Should().BeEmpty();
            result.LauncherConfigurationFile.Should().Be(Paths.LauncherConfigurationFileName);
            result.LegacyConfigurationFile.Should().Be(Paths.LegacyConfigurationFileName);
        }

        [Fact]
        public async Task Service_options_are_bound()
        {
            var result = await _launcher.InvokeAsync("install",
                "--service-name", "my-service",
                "--service-display-name", "My Service",
                "--service-description", "Runs the launcher",
                "--delayed-start");

            result.ShouldHaveRun("install");
            var options = result.OptionsAs<InstallOptions>();
            options.ServiceName.Should().Be("my-service");
            options.ServiceDisplayName.Should().Be("My Service");
            options.ServiceDescription.Should().Be("Runs the launcher");
            options.DelayedStart.Should().BeTrue();
            result.ConfiguredProperties.Should().BeEmpty("service options are not part of the launcher configuration");
        }

        [Fact]
        public async Task Launcher_options_are_bound_next_to_the_service_options()
        {
            var result = await _launcher.InvokeAsync("install",
                "--cashbox-id", CashboxId,
                "--access-token", "secret-token",
                "--service-name", "my-service",
                "--sandbox",
                "--launcher-configuration-file", "my-launcher.json");

            result.ShouldHaveRun("install");
            result.OptionsAs<InstallOptions>().ServiceName.Should().Be("my-service");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string>
            {
                ["cashboxId"] = CashboxId,
                ["accessToken"] = "secret-token",
                ["sandbox"] = "true",
            });
            result.LauncherConfigurationFile.Should().Be("my-launcher.json");
        }

        [Fact]
        public async Task Arguments_after_the_double_dash_are_kept_for_the_installed_service()
        {
            var result = await _launcher.InvokeAsync("install", "--service-name", "my-service", "--", "--use-offline", "--download-retry", "3");

            result.ShouldHaveRun("install");
            result.OptionsAs<InstallOptions>().ServiceName.Should().Be("my-service");
            result.SubArguments.Should().Equal("--use-offline", "--download-retry", "3");
        }

        [Fact]
        public async Task Unknown_option_is_rejected()
        {
            var result = await _launcher.InvokeAsync("install", "--bogus-option", "1");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Run_only_options_are_rejected()
        {
            var result = await _launcher.InvokeAsync("install", "--download-retry", "3");

            result.ShouldBeRejected();
        }
    }

    public class UninstallCommandTests
    {
        private const string CashboxId = "2f9a1c3e-7a63-4a43-9a64-6f1d2f0f5b11";

        private readonly LauncherCli _launcher = new();

        [Fact]
        public async Task Without_options_nothing_is_set()
        {
            var result = await _launcher.InvokeAsync("uninstall");

            result.ShouldHaveRun("uninstall");
            result.OptionsAs<UninstallOptions>().ServiceName.Should().BeNull();
            result.ConfiguredProperties.Should().BeEmpty();
        }

        [Fact]
        public async Task Service_name_and_launcher_options_are_bound()
        {
            var result = await _launcher.InvokeAsync("uninstall",
                "--service-name", "my-service",
                "--cashbox-id", CashboxId,
                "--launcher-configuration-file", "my-launcher.json");

            result.ShouldHaveRun("uninstall");
            result.OptionsAs<UninstallOptions>().ServiceName.Should().Be("my-service");
            result.ConfiguredProperties.Should().Equal(new Dictionary<string, string> { ["cashboxId"] = CashboxId });
            result.LauncherConfigurationFile.Should().Be("my-launcher.json");
        }

        [Fact]
        public async Task Unknown_option_is_rejected()
        {
            var result = await _launcher.InvokeAsync("uninstall", "--bogus-option", "1");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Install_only_options_are_rejected()
        {
            var result = await _launcher.InvokeAsync("uninstall", "--delayed-start");

            result.ShouldBeRejected();
        }
    }
}
