using System.Text.RegularExpressions;

namespace fiskaltrust.Launcher.Middleware.Signing
{
    /// <summary>
    /// Recognizes the SCU urls of the fiskaltrust signing services (<c>https://signing[-sandbox].fiskaltrust.&lt;market&gt;</c>).
    /// Instead of hosting such an SCU in this process or connecting to it like to any other network endpoint, the queue
    /// talks to the signing service directly, authenticated with the cashbox id and access token (see the <c>SigningXXSSCD</c> classes).
    /// </summary>
    public static partial class SigningScu
    {
        [GeneratedRegex(@"^https://signing(-sandbox)?\.fiskaltrust\.(?<market>[a-z]{2})(:443)?(/|$)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
        private static partial Regex SigningUrl();

        /// <param name="market">Only a signing service of this market (e.g. "IT") matches.</param>
        public static bool IsSigningUrl(string? url, string market)
        {
            if (string.IsNullOrEmpty(url))
            {
                return false;
            }

            var match = SigningUrl().Match(url);
            return match.Success && match.Groups["market"].Value.Equals(market, StringComparison.OrdinalIgnoreCase);
        }
    }
}
