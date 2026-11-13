using System.CommandLine;
using fiskaltrust.Launcher.Commands;
using fiskaltrust.Launcher.Extensions;
using fiskaltrust.Launcher.Helpers;

var runCommand = new RunCommand();

if (!args.Any())
{
    args = [runCommand.Name];
}

var subArguments = new SubArguments(args.SkipWhile(a => a != "--").Skip(1));
args = args.TakeWhile(a => a != "--").ToArray();

runCommand.SetAction(parseResult => RunWithHost(host =>
    CommonHandler.HandleAsync<RunOptions, RunServices>(runCommand.BindCommonOptions(parseResult), runCommand.BindRunOptions(parseResult), host, RunHandler.HandleAsync)));

var runMonolithicCommand = new RunMonolithicCommand();
runMonolithicCommand.SetAction(parseResult => RunWithHost(host =>
    CommonHandler.HandleAsync<RunMonolithicOptions, RunServices>(runMonolithicCommand.BindCommonOptions(parseResult), runMonolithicCommand.BindRunOptions(parseResult), host, RunMonolithicHandler.HandleAsync)));


var hostCommand = new HostCommand() { Hidden = true };
hostCommand.SetAction(parseResult => RunWithHost(host =>
    HostHandler.HandleAsync(hostCommand.BindHostOptions(parseResult), host.Services.GetRequiredService<HostServices>())));

var installCommand = new InstallCommand();
installCommand.SetAction(parseResult => RunWithHost(host =>
    CommonHandler.HandleAsync<InstallOptions, InstallServices>(installCommand.BindCommonOptions(parseResult), installCommand.BindInstallOptions(parseResult), host, InstallHandler.HandleAsync)));

var uninstallCommand = new UninstallCommand();
uninstallCommand.SetAction(parseResult => RunWithHost(host =>
    CommonHandler.HandleAsync<UninstallOptions, UninstallServices>(uninstallCommand.BindCommonOptions(parseResult), uninstallCommand.BindUninstallOptions(parseResult), host, UninstallHandler.HandleAsync)));

var doctorCommand = new DoctorCommand();
doctorCommand.SetAction(parseResult => RunWithHost(host =>
    CommonHandler.HandleAsync<DoctorOptions, DoctorServices>(doctorCommand.BindCommonOptions(parseResult), doctorCommand.BindDoctorOptions(parseResult), host, DoctorHandler.HandleAsync)));

var rootCommand = new RootCommand("Launcher for the fiskaltrust.Middleware");
rootCommand.Subcommands.Add(runCommand);
rootCommand.Subcommands.Add(runMonolithicCommand);
rootCommand.Subcommands.Add(hostCommand);
rootCommand.Subcommands.Add(installCommand);
rootCommand.Subcommands.Add(uninstallCommand);
rootCommand.Subcommands.Add(new ConfigCommand());
rootCommand.Subcommands.Add(doctorCommand);

// Response files (@file) and the default process termination handling of System.CommandLine are disabled,
// as the launcher handles shutdown itself through the host lifetime.
var parserConfiguration = new ParserConfiguration
{
    ResponseFileTokenReplacer = null
};

var invocationConfiguration = new InvocationConfiguration
{
    ProcessTerminationTimeout = null,
    EnableDefaultExceptionHandler = false
};

return await rootCommand.Parse(args, parserConfiguration).InvokeAsync(invocationConfiguration);

async Task<int> RunWithHost(Func<IHost, Task<int>> handler)
{
    using var host = Host.CreateDefaultBuilder()
        .UseCustomHostLifetime()
        .ConfigureServices(services => services
            .Configure<Microsoft.Extensions.Hosting.HostOptions>(opts => opts.ShutdownTimeout = TimeSpan.FromSeconds(45))
            .AddSingleton(_ => subArguments)
            .AddSingleton(_ => new LauncherProcessId(Environment.ProcessId))
            .AddSingleton(_ => new LauncherExecutablePath
            {
                Path = Environment.ProcessPath ?? throw new Exception("Could not find launcher executable")
            })
            .AddSingleton<SelfUpdater>()
            .AddSingleton<RunServices>()
            .AddSingleton<HostServices>()
            .AddSingleton<InstallServices>()
            .AddSingleton<UninstallServices>()
            .AddSingleton<DoctorServices>())
        .Build();

    await host.StartAsync();
    var exitCode = await handler(host);
    await host.StopAsync();

    return exitCode;
}
