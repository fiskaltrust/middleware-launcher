using fiskaltrust.Launcher.Middleware.Signing;
using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    public class SigningScuTests
    {
        [Theory]
        [InlineData("https://signing.fiskaltrust.at")]
        [InlineData("https://signing-sandbox.fiskaltrust.at")]
        [InlineData("https://signing-sandbox.fiskaltrust.at/")]
        [InlineData("https://signing.fiskaltrust.at:443")]
        [InlineData("HTTPS://SIGNING.FISKALTRUST.AT")]
        public void ShouldUse_SigningServiceOfTheMarket_ShouldBeTrue(string url)
        {
            SigningATSSCD.ShouldUse(url).Should().BeTrue();
        }

        [Theory]
        [InlineData(null)]
        [InlineData("")]
        [InlineData("http://signing.fiskaltrust.at")]
        [InlineData("https://signing.fiskaltrust.de")]
        [InlineData("https://signing.fiskaltrust.at.evil.com")]
        [InlineData("https://evil.com/signing.fiskaltrust.at")]
        [InlineData("grpc://localhost:1000")]
        public void ShouldUse_OtherUrl_ShouldBeFalse(string? url)
        {
            SigningATSSCD.ShouldUse(url).Should().BeFalse();
        }

        [Fact]
        public void ShouldUse_ShouldOnlyMatchTheMarketOfTheClient()
        {
            SigningITITSSCD.ShouldUse("https://signing.fiskaltrust.it").Should().BeTrue();
            SigningITITSSCD.ShouldUse("https://signing.fiskaltrust.at").Should().BeFalse();
            SigningIBESSCD.ShouldUse("https://signing-sandbox.fiskaltrust.be").Should().BeTrue();
            SigningIBESSCD.ShouldUse("https://signing-sandbox.fiskaltrust.es").Should().BeFalse();
            SigningESSSCD.ShouldUse("https://signing-sandbox.fiskaltrust.es").Should().BeTrue();
            SigningESSSCD.ShouldUse("https://signing-sandbox.fiskaltrust.pl").Should().BeFalse();
            SigningIPLSSCD.ShouldUse("https://signing-sandbox.fiskaltrust.pl/sandbox").Should().BeTrue();
            SigningIPLSSCD.ShouldUse("https://signing-sandbox.fiskaltrust.it").Should().BeFalse();
        }
    }
}
