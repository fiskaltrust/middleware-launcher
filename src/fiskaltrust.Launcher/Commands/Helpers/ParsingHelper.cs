namespace fiskaltrust.Launcher.Commands.Helpers;

internal static class ParsingHelper
{
    public static Uri? Uri(System.CommandLine.Parsing.ArgumentResult result)
    {
        var value = result.Tokens.Single().Value;
        if (System.Uri.TryCreate(value, UriKind.RelativeOrAbsolute, out var uri))
        {
            return uri;
        }

        result.AddError($"Cannot parse argument '{value}' for option '{(result.Parent as System.CommandLine.Parsing.OptionResult)?.Option.Name}' as expected type '{typeof(Uri)}'.");
        return null;
    }
}
