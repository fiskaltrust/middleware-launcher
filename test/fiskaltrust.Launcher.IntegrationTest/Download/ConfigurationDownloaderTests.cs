using System;
using System.Net;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading.Tasks;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Launcher.Download;
using Xunit;
using FluentAssertions;
using Polly.Timeout;

namespace fiskaltrust.Launcher.IntegrationTest.Download
{
    public class ConfigurationDownloaderTests
    {
        [Fact]
        public async Task DownloadConfigurationAsync_ShouldRetryOnFailure()
        {
            var config = new LauncherConfiguration 
            { 
                UseOffline = false,
                DownloadRetry = 3,
                CashboxConfigurationFile = "config.json",
                ConfigurationUrl = new Uri("http://localhost:5000/"),
                CashboxId = Guid.NewGuid(),
                AccessToken = "test_token",
            };

            StubHttpMessageHandler handler = null!;
            handler = new StubHttpMessageHandler((_, _) =>
            {
                if (handler.CallCount <= 2)
                {
                    throw new HttpRequestException();
                }
                return Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK));
            });

            var httpClient = new HttpClient(handler);
            var downloader = new ConfigurationDownloader(config, httpClient);

            var clientCurve = ECDiffieHellman.Create();

            var result = await downloader.DownloadConfigurationAsync(clientCurve);

            result.Should().BeTrue();  
            handler.CallCount.Should().Be(3);
        }
        
        [Fact]
        public async Task DownloadConfigurationAsync_ShouldTimeout()
        {
            var config = new LauncherConfiguration 
            { 
                UseOffline = false,
                DownloadRetry = 3,
                DownloadTimeoutSec = 1,
                CashboxConfigurationFile = "config.json",
                ConfigurationUrl = new Uri("http://localhost:6000/"),
                CashboxId = Guid.NewGuid(),
                AccessToken = "test_token",
            };

            var handler = new StubHttpMessageHandler((_, _) =>
                Task.Delay(TimeSpan.FromSeconds(4))
                    .ContinueWith(_ => new HttpResponseMessage(HttpStatusCode.OK)));

            var httpClient = new HttpClient(handler);
            var downloader = new ConfigurationDownloader(config, httpClient);

            var clientCurve = ECDiffieHellman.Create();
            await Assert.ThrowsAsync<TaskCanceledException>(() => downloader.DownloadConfigurationAsync(clientCurve));
        }
    }
}
