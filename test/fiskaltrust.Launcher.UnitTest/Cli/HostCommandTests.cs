using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Cli
{
    /// <summary>
    /// <c>launcher host</c> is the hidden command the launcher uses to start each package in its own process
    /// (see ProcessHostMonarch). Users are not expected to call it.
    /// </summary>
    public class HostCommandTests
    {
        private readonly LauncherCli _launcher = new();

        [Fact]
        public async Task Accepts_the_arguments_the_launcher_starts_it_with()
        {
            var result = await _launcher.InvokeAsync("host",
                "--plebeian-configuration", "cGxlYmVpYW4=",
                "--launcher-configuration", "bGF1bmNoZXI=");

            result.ShouldHaveRun("host");
            var options = result.OptionsAs<fiskaltrust.Launcher.Commands.HostOptions>();
            options.PlebeianConfiguration.Should().Be("cGxlYmVpYW4=");
            options.LauncherConfiguration.Should().Be("bGF1bmNoZXI=");
            options.NoProcessHostService.Should().BeFalse();
        }

        [Fact]
        public async Task Process_host_service_can_be_disabled()
        {
            var result = await _launcher.InvokeAsync("host",
                "--plebeian-configuration", "cGxlYmVpYW4=",
                "--launcher-configuration", "bGF1bmNoZXI=",
                "--no-process-host-service");

            result.ShouldHaveRun("host");
            result.OptionsAs<fiskaltrust.Launcher.Commands.HostOptions>().NoProcessHostService.Should().BeTrue();
        }

        [Fact]
        public async Task Unknown_option_is_rejected()
        {
            var result = await _launcher.InvokeAsync("host", "--bogus-option", "1");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Launcher_options_are_rejected()
        {
            var result = await _launcher.InvokeAsync("host", "--cashbox-id", "2f9a1c3e-7a63-4a43-9a64-6f1d2f0f5b11");

            result.ShouldBeRejected();
        }
    }
}
