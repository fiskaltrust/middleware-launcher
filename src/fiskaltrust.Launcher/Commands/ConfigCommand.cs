using System.CommandLine;
using DiffPlex.DiffBuilder;
using DiffPlex.DiffBuilder.Model;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Common.Constants;
using fiskaltrust.Launcher.Common.Extensions;
using fiskaltrust.Launcher.Configuration;
using fiskaltrust.Launcher.Extensions;
using Microsoft.AspNetCore.DataProtection;
using Microsoft.Extensions.Logging;
using Serilog;
using ILogger = Microsoft.Extensions.Logging.ILogger;
using LoggerExtensions = fiskaltrust.Launcher.Common.Extensions.LoggerExtensions;

namespace fiskaltrust.Launcher.Commands
{

    public class ConfigCommand : Command
    {
        // These select which files the `set` and `get` subcommands operate on, so they must be passed
        // before the subcommand (`config --launcher-configuration-file <file> set ...`). Options after the
        // subcommand are the properties to set or get.
        public Option<string> LauncherConfigurationFileOption { get; } = new("--launcher-configuration-file")
        {
            DefaultValueFactory = _ => Paths.LauncherConfigurationFileName
        };
        public Option<string> LegacyConfigurationFileOption { get; } = new("--legacy-configuration-file")
        {
            DefaultValueFactory = _ => Paths.LegacyConfigurationFileName
        };

        public ConfigSetCommand SetCommand { get; } = new();
        public ConfigGetCommand GetCommand { get; } = new();

        public ConfigCommand() : base("config")
        {
            Options.Add(new Option<string?>("--launcher-version"));

            Options.Add(new Option<Guid?>("--cashbox-id"));
            Options.Add(new Option<string?>("--access-token"));
            Options.Add(new Option<bool>("--sandbox"));
            Options.Add(new Option<string?>("--log-folder"));
            Options.Add(new Option<LogLevel?>("--log-level", "-v", "--verbosity")
            {
                Description = "Set the log level of the application."
            });

            Options.Add(LauncherConfigurationFileOption);
            Options.Add(LegacyConfigurationFileOption);

            SetCommand.SetAction(parseResult => ConfigSetHandler.HandleAsync(BindSetOptions(parseResult)));
            Subcommands.Add(SetCommand);

            GetCommand.SetAction(parseResult => ConfigGetHandler.HandleAsync(BindGetOptions(parseResult)));
            Subcommands.Add(GetCommand);
        }

        public ConfigSetOptions BindSetOptions(ParseResult parseResult) => new(
            SetCommand.BindLauncherConfiguration(parseResult),
            parseResult.GetValue(LauncherConfigurationFileOption)!);

        public ConfigGetOptions BindGetOptions(ParseResult parseResult) => new()
        {
            AccessToken = parseResult.GetValue(GetCommand.AccessTokenOption),
            CashBoxConfigurationFile = parseResult.GetValue(GetCommand.CashboxConfigurationFileOption),
            LauncherConfigurationFile = parseResult.GetValue(LauncherConfigurationFileOption),
            LegacyConfigurationFile = parseResult.GetValue(LegacyConfigurationFileOption),
        };
    }

    public class ConfigSetCommand : RunCommand
    {
        public Option<SemanticVersioning.Range?> LauncherVersionOption { get; } = new("--launcher-version")
        {
            CustomParser = result =>
            {
                var value = result.Tokens.Single().Value;
                if (SemanticVersioning.Range.TryParse(value, out var range))
                {
                    return range;
                }

                result.AddError($"Cannot parse argument '{value}' for option '--launcher-version' as a version range.");
                return null;
            }
        };

        public ConfigSetCommand() : base("set", false)
        {
            Options.Add(LauncherVersionOption);
        }

        public override LauncherConfiguration BindLauncherConfiguration(ParseResult parseResult)
        {
            var configuration = base.BindLauncherConfiguration(parseResult);
            configuration.LauncherVersion = parseResult.GetValue(LauncherVersionOption);
            return configuration;
        }
    }

    public class ConfigSetOptions
    {
        public ConfigSetOptions(LauncherConfiguration argsLauncherConfiguration, string launcherConfigurationFile)
        {
            ArgsLauncherConfiguration = argsLauncherConfiguration;
            LauncherConfigurationFile = launcherConfigurationFile;
        }

        public LauncherConfiguration ArgsLauncherConfiguration { get; set; }
        public string LauncherConfigurationFile { get; set; }
    }

    public static class ConfigSetHandler
    {
        public static async Task<int> HandleAsync(ConfigSetOptions configSetOptions)
        {
            Log.Logger = new LoggerConfiguration()
                .AddLoggingConfiguration()
                .CreateLogger();

            var logger = Serilog.Log.Logger.ToDotnetLogger();

            LauncherConfiguration launcherConfiguration;
            string rawLauncherConfigurationOld = "{\n}";

            IDataProtector dataProtector;
            if (!File.Exists(configSetOptions.LauncherConfigurationFile))
            {
                if (configSetOptions.ArgsLauncherConfiguration.AccessToken is null)
                {
                    logger.LauncherConfigFileNotExist(configSetOptions.LauncherConfigurationFile);
                    logger.SpecifyAccessTokenParameter();
                    return 1;
                }

                logger.LauncherConfigFileNotExistCreating(configSetOptions.LauncherConfigurationFile);
                launcherConfiguration = new LauncherConfiguration();

                dataProtector = DataProtectionExtensions.Create(configSetOptions.ArgsLauncherConfiguration).CreateProtector(LauncherConfiguration.DATA_PROTECTION_DATA_PURPOSE);
            }
            else
            {
                try
                {
                    launcherConfiguration = LauncherConfiguration.Deserialize(await File.ReadAllTextAsync(configSetOptions.LauncherConfigurationFile));
                }
                catch (Exception e)
                {
                    logger.CouldNotReadLauncherConfigGeneral(e);
                    return 1;
                }

                if (configSetOptions.ArgsLauncherConfiguration.AccessToken is null && launcherConfiguration?.AccessToken is null)
                {
                    logger.SpecifyAccessTokenInConfig();
                    return 1;
                }

                dataProtector = DataProtectionExtensions.Create(configSetOptions.ArgsLauncherConfiguration).CreateProtector(LauncherConfiguration.DATA_PROTECTION_DATA_PURPOSE);

                try
                {
                    launcherConfiguration!.Decrypt(dataProtector);
                }
                catch (Exception e)
                {
                    logger.ErrorDecryptingLauncherConfig(e);
                }

                try
                {
                    rawLauncherConfigurationOld = launcherConfiguration!.Serialize(true, true);
                }
                catch (Exception e)
                {
                    logger.ErrorReserialisingLauncherConfig(e);
                    return 1;
                }
            }

            launcherConfiguration.OverwriteWith(configSetOptions.ArgsLauncherConfiguration);

            string rawLauncherConfigurationNew;
            rawLauncherConfigurationNew = launcherConfiguration.Serialize(true, true);

            try
            {
                launcherConfiguration.Encrypt(dataProtector);
            }
            catch (Exception e)
            {
                logger.ErrorEncryptingLauncherConfig(e);
            }

            try
            {
                await File.WriteAllTextAsync(configSetOptions.LauncherConfigurationFile, launcherConfiguration.Serialize(true, true));
            }
            catch (Exception e)
            {
                logger.CouldNotWriteLauncherConfig(e);
                return 1;
            }

            logger.SetValuesInLauncherConfig(configSetOptions.LauncherConfigurationFile);

            var diff = InlineDiffBuilder.Diff(rawLauncherConfigurationOld, rawLauncherConfigurationNew);
            var savedColor = Console.ForegroundColor;
            foreach (var line in diff.Lines)
            {
                switch (line.Type)
                {
                    case ChangeType.Inserted:
                        Console.ForegroundColor = ConsoleColor.Green;
                        Console.Write("+ ");
                        break;
                    case ChangeType.Deleted:
                        Console.ForegroundColor = ConsoleColor.Red;
                        Console.Write("- ");
                        break;
                    default:
                        Console.ForegroundColor = savedColor;
                        Console.Write("  ");
                        break;
                }

                Console.WriteLine(line.Text);
            }
            Console.ForegroundColor = savedColor;

            return 0;
        }
    }

    public class ConfigGetCommand : Command
    {
        public Option<string?> AccessTokenOption { get; } = new("--access-token");
        public Option<string?> CashboxConfigurationFileOption { get; } = new("--cashbox-configuration-file");

        public ConfigGetCommand() : base("get")
        {
            Options.Add(AccessTokenOption);
            Options.Add(CashboxConfigurationFileOption);
        }
    }

    public class ConfigGetOptions
    {
        public string? AccessToken { get; set; }
        public string? LauncherConfigurationFile { get; set; }
        public string? LegacyConfigurationFile { get; set; }
        public string? CashBoxConfigurationFile { get; set; }
    }

    public static class ConfigGetHandler
    {
        public static async Task<int> HandleAsync(ConfigGetOptions configGetOptions)
        {
            Log.Logger = new LoggerConfiguration()
                .AddLoggingConfiguration()
                .CreateLogger();

            var logger = Serilog.Log.Logger.ToDotnetLogger();

            LauncherConfiguration? localConfiguration = null;
            if (configGetOptions.LauncherConfigurationFile is not null)
            {
                localConfiguration = await ReadLauncherConfiguration(configGetOptions.LauncherConfigurationFile, configGetOptions.AccessToken, LauncherConfiguration.Deserialize, logger);

                if (localConfiguration is not null)
                {
                    logger.LocalConfigurationInfo(configGetOptions.LauncherConfigurationFile!, localConfiguration.Serialize(true, true));
                }
            }

            if (configGetOptions.LegacyConfigurationFile is not null && File.Exists(configGetOptions.LegacyConfigurationFile))
            {
                LauncherConfiguration? legacyConfiguration = await LegacyConfigFileReader.ReadLegacyConfigFile(configGetOptions.LegacyConfigurationFile);

                if (legacyConfiguration is not null)
                {
                    logger.LegacyConfigurationInfo(configGetOptions.LegacyConfigurationFile!, legacyConfiguration.Serialize(true, true));
                }
            }

            configGetOptions.CashBoxConfigurationFile ??= localConfiguration?.CashboxConfigurationFile;
            if (configGetOptions.CashBoxConfigurationFile is not null && File.Exists(configGetOptions.CashBoxConfigurationFile))
            {
                LauncherConfiguration? remoteConfiguration = await ReadLauncherConfiguration(configGetOptions.CashBoxConfigurationFile, configGetOptions.AccessToken, LauncherConfigurationInCashBoxConfiguration.Deserialize, logger);

                if (remoteConfiguration is not null)
                {
                    logger.RemoteConfigurationInfo(configGetOptions.CashBoxConfigurationFile!, remoteConfiguration.Serialize(true, true));
                }
            }

            return 0;
        }

        public static async Task<LauncherConfiguration?> ReadLauncherConfiguration(string launcherConfigurationFile, string? accessToken, Func<string, Task<LauncherConfiguration?>> deserialize, ILogger logger)
        {
            LauncherConfiguration? launcherConfiguration = null;
            try
            {
                launcherConfiguration = await deserialize(await File.ReadAllTextAsync(launcherConfigurationFile));
            }
            catch (Exception e)
            {
                logger.CouldNotReadLauncherConfig(e, launcherConfigurationFile);
            }

            if (launcherConfiguration is null)
            {
                return null;
            }

            if (accessToken is null && launcherConfiguration!.AccessToken is null)
            {
                logger.ToDecryptSpecifyAccessToken();
            }
            else
            {
                var dataProtector = DataProtectionExtensions.Create(launcherConfiguration).CreateProtector(LauncherConfiguration.DATA_PROTECTION_DATA_PURPOSE);

                try
                {
                    launcherConfiguration!.Decrypt(dataProtector);
                }
                catch (Exception e)
                {
                    logger.ErrorDecryptingLauncherConfig(e, launcherConfigurationFile);
                }
            }

            return launcherConfiguration;
        }

        public static Task<LauncherConfiguration?> ReadLauncherConfiguration(string launcherConfigurationFile, string? accessToken, Func<string, LauncherConfiguration?> deserialize, ILogger logger) => ReadLauncherConfiguration(launcherConfigurationFile, accessToken, (content) => Task.FromResult(deserialize(content)), logger);
    }
}
