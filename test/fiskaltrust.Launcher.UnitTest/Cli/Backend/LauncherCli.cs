using System.CommandLine;
using fiskaltrust.Launcher.Commands;
using fiskaltrust.Launcher.Common.Configuration;

namespace fiskaltrust.Launcher.UnitTest.Cli
{
    /// <summary>
    /// Backend for System.CommandLine 2.0.x.
    ///
    /// Builds the same command tree as <c>src/fiskaltrust.Launcher/Program.cs</c>, but instead of running the real
    /// handlers it records which command was reached and which options were bound for it. The binding itself is
    /// done by the production code (<c>Bind…Options</c>), so the tests observe what the launcher would receive.
    ///
    /// This is the only file that knows about the System.CommandLine API. To run the tests against another version
    /// of the library, replace this file (see README.md in this folder) and keep the public surface unchanged.
    /// </summary>
    public class LauncherCli
    {
        public async Task<LauncherInvocation> InvokeAsync(params string[] args)
        {
            // Same argument preprocessing as Program.cs
            var runCommand = new RunCommand();
            if (!args.Any())
            {
                args = [runCommand.Name];
            }

            var subArguments = args.SkipWhile(a => a != "--").Skip(1).ToList();
            args = args.TakeWhile(a => a != "--").ToArray();

            LauncherInvocation? reached = null;
            var output = new StringWriter();

            Task<int> Reached(string command, object options, LauncherConfiguration? configuration, string? launcherConfigurationFile, string? legacyConfigurationFile)
            {
                reached = new LauncherInvocation(0, "", command, options, configuration, launcherConfigurationFile, legacyConfigurationFile, subArguments);
                return Task.FromResult(0);
            }

            Task<int> ReachedCommon(string command, CommonOptions common, object options)
                => Reached(command, options, common.ArgsLauncherConfiguration, common.LauncherConfigurationFile, common.LegacyConfigurationFile);

            // Same command tree as Program.cs
            runCommand.SetAction(p => ReachedCommon("run", runCommand.BindCommonOptions(p), runCommand.BindRunOptions(p)));

            var hostCommand = new HostCommand() { Hidden = true };
            hostCommand.SetAction(p => Reached("host", hostCommand.BindHostOptions(p), null, null, null));

            var installCommand = new InstallCommand();
            installCommand.SetAction(p => ReachedCommon("install", installCommand.BindCommonOptions(p), installCommand.BindInstallOptions(p)));

            var uninstallCommand = new UninstallCommand();
            uninstallCommand.SetAction(p => ReachedCommon("uninstall", uninstallCommand.BindCommonOptions(p), uninstallCommand.BindUninstallOptions(p)));

            var doctorCommand = new DoctorCommand();
            doctorCommand.SetAction(p =>
            {
                var options = doctorCommand.BindDoctorOptions(p);
                return Reached("doctor", options, options.ArgsLauncherConfiguration, options.LauncherConfigurationFile, options.LegacyConfigurationFile);
            });

            var configCommand = new ConfigCommand();
            configCommand.SetCommand.SetAction(p =>
            {
                var options = configCommand.BindSetOptions(p);
                return Reached("config set", options, options.ArgsLauncherConfiguration, options.LauncherConfigurationFile, null);
            });
            configCommand.GetCommand.SetAction(p =>
            {
                var options = configCommand.BindGetOptions(p);
                return Reached("config get", options, null, options.LauncherConfigurationFile, options.LegacyConfigurationFile);
            });

            var rootCommand = new RootCommand("Launcher for the fiskaltrust.Middleware");
            rootCommand.Subcommands.Add(runCommand);
            rootCommand.Subcommands.Add(hostCommand);
            rootCommand.Subcommands.Add(installCommand);
            rootCommand.Subcommands.Add(uninstallCommand);
            rootCommand.Subcommands.Add(configCommand);
            rootCommand.Subcommands.Add(doctorCommand);

            int exitCode;
            try
            {
                exitCode = await rootCommand
                    .Parse(args, new ParserConfiguration { ResponseFileTokenReplacer = null })
                    .InvokeAsync(new InvocationConfiguration
                    {
                        Output = output,
                        Error = output,
                        ProcessTerminationTimeout = null,
                        EnableDefaultExceptionHandler = false
                    });
            }
            catch (Exception e)
            {
                return new LauncherInvocation(1, e.Message, null, null, null, null, null, subArguments) { UnhandledException = e };
            }

            return reached is null
                ? new LauncherInvocation(exitCode, output.ToString(), null, null, null, null, null, subArguments)
                : reached with { ExitCode = exitCode, Output = output.ToString() };
        }
    }
}
