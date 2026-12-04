using System.Text.Json;
using fiskaltrust.Launcher.Common.Configuration;
using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Cli
{
    /// <summary>
    /// What happened when the launcher was invoked with a given command line.
    ///
    /// This type is the contract between the tests and the version specific <see cref="LauncherCli"/> backend.
    /// It must stay free of anything that depends on the System.CommandLine version.
    /// </summary>
    public record LauncherInvocation(
        int ExitCode,
        string Output,
        string? Command,
        object? Options,
        LauncherConfiguration? Configuration,
        string? LauncherConfigurationFile,
        string? LegacyConfigurationFile,
        IReadOnlyList<string> SubArguments)
    {
        /// <summary>Set when parsing or binding threw instead of producing a normal result (the launcher would crash).</summary>
        public Exception? UnhandledException { get; init; }
        /// <summary>
        /// The properties that were explicitly set by the command line, keyed like in the launcher configuration file
        /// (e.g. <c>sandbox</c> → <c>true</c>). Everything that was not passed is absent, because it must not
        /// overwrite values from the configuration files.
        /// </summary>
        public IReadOnlyDictionary<string, string> ConfiguredProperties
        {
            get
            {
                if (Configuration is null)
                {
                    return new Dictionary<string, string>();
                }

                using var document = JsonDocument.Parse(Configuration.Serialize());
                return document.RootElement.EnumerateObject().ToDictionary(
                    property => property.Name,
                    property => property.Value.ValueKind == JsonValueKind.String
                        ? property.Value.GetString()!
                        : property.Value.GetRawText());
            }
        }

        public T OptionsAs<T>() where T : class
        {
            Options.Should().BeOfType<T>(Output);
            return (T)Options!;
        }
    }

    public static class LauncherInvocationAssertions
    {
        /// <summary>The command line was accepted and the handler of <paramref name="command"/> was reached.</summary>
        public static LauncherInvocation ShouldHaveRun(this LauncherInvocation invocation, string command)
        {
            invocation.UnhandledException.Should().BeNull("the command line should be accepted");
            invocation.Command.Should().Be(command, "the command line should be accepted. Output: {0}", invocation.Output);
            invocation.ExitCode.Should().Be(0);
            return invocation;
        }

        /// <summary>The command line was refused by the parser: no handler ran and the exit code is non-zero.</summary>
        public static LauncherInvocation ShouldBeRejected(this LauncherInvocation invocation)
        {
            invocation.UnhandledException.Should().BeNull("a bad command line should be reported as a parse error, not crash the launcher");
            invocation.Command.Should().BeNull("the command line should be rejected, but the handler of '{0}' ran", invocation.Command);
            invocation.ExitCode.Should().NotBe(0);
            return invocation;
        }
    }
}
