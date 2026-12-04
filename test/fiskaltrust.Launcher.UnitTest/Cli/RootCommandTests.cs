using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Cli
{
    /// <summary>Behaviour of the launcher command line that is not specific to a single command.</summary>
    public class RootCommandTests
    {
        private readonly LauncherCli _launcher = new();

        [Fact]
        public async Task Without_arguments_the_run_command_is_used()
        {
            var result = await _launcher.InvokeAsync();

            result.ShouldHaveRun("run");
            result.ConfiguredProperties.Should().BeEmpty();
        }

        [Theory]
        [InlineData("run")]
        [InlineData("install")]
        [InlineData("uninstall")]
        [InlineData("doctor")]
        [InlineData("host")]
        [InlineData("config set")]
        [InlineData("config get")]
        public async Task Every_command_can_be_called(string command)
        {
            var result = await _launcher.InvokeAsync(command.Split(' '));

            result.ShouldHaveRun(command);
        }

        [Fact]
        public async Task Unknown_command_is_rejected_and_named_in_the_output()
        {
            var result = await _launcher.InvokeAsync("bogus-command");

            result.ShouldBeRejected();
            result.ExitCode.Should().Be(1);
            result.Output.Should().Contain("bogus-command");
        }

        [Fact]
        public async Task Rejected_option_is_named_in_the_output()
        {
            var result = await _launcher.InvokeAsync("run", "--bogus-option");

            result.ShouldBeRejected();
            result.ExitCode.Should().Be(1);
            result.Output.Should().Contain("--bogus-option");
        }

        [Fact]
        public async Task Command_names_are_case_sensitive()
        {
            var result = await _launcher.InvokeAsync("Run");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Options_without_a_command_are_rejected()
        {
            // Only an empty command line defaults to `run`.
            var result = await _launcher.InvokeAsync("--sandbox");

            result.ShouldBeRejected();
        }

        [Fact]
        public async Task Config_without_set_or_get_is_rejected()
        {
            var result = await _launcher.InvokeAsync("config");

            result.ShouldBeRejected();
        }

        [Theory]
        [InlineData("--help")]
        [InlineData("-h")]
        [InlineData("-?")]
        [InlineData("/?")]
        public async Task Help_lists_the_public_commands_and_runs_nothing(string helpOption)
        {
            var result = await _launcher.InvokeAsync(helpOption);

            result.Command.Should().BeNull();
            result.ExitCode.Should().Be(0);
            result.Output.Should().Contain("Launcher for the fiskaltrust.Middleware");
            result.Output.Should().ContainAll("run", "install", "uninstall", "config", "doctor");
        }

        [Fact]
        public async Task Help_does_not_list_the_internal_host_command()
        {
            var result = await _launcher.InvokeAsync("--help");

            result.Output.Split('\n').Should().NotContain(line => line.TrimStart().StartsWith("host"));
        }

        [Fact]
        public async Task Command_help_lists_the_options_with_their_aliases_and_runs_nothing()
        {
            var result = await _launcher.InvokeAsync("run", "--help");

            result.Command.Should().BeNull();
            result.ExitCode.Should().Be(0);
            result.Output.Should().ContainAll("--cashbox-id", "--access-token", "--sandbox", "--log-level", "-v", "--verbosity");
        }

        [Fact]
        public async Task Version_is_printed_and_nothing_runs()
        {
            var result = await _launcher.InvokeAsync("--version");

            result.Command.Should().BeNull();
            result.ExitCode.Should().Be(0);
            result.Output.Should().NotBeNullOrWhiteSpace();
        }

        [Fact]
        public async Task Response_files_are_not_expanded()
        {
            var responseFile = Path.GetTempFileName();
            try
            {
                await File.WriteAllTextAsync(responseFile, "--sandbox");

                var result = await _launcher.InvokeAsync("run", $"@{responseFile}");

                result.ShouldBeRejected();
            }
            finally
            {
                File.Delete(responseFile);
            }
        }

        [Fact]
        public async Task Directives_are_not_interpreted()
        {
            var result = await _launcher.InvokeAsync("[diagram]", "run");

            result.ShouldBeRejected();
        }
    }
}
