using fiskaltrust.Launcher.Clients;
using fiskaltrust.Launcher.Common.Configuration;
using fiskaltrust.Middleware.Abstractions;
using FluentAssertions;

namespace fiskaltrust.Launcher.UnitTest.Middleware
{
    /// <summary>
    /// The monolithic launcher references the middleware projects, which pull in other versions of the System.ServiceModel packages
    /// than the SOAP client of the launcher was built against. Mixed versions (e.g. Primitives 8.x with NetTcp 4.x) make the SOAP
    /// client fail with a <see cref="MissingMethodException"/> as soon as it creates a net.tcp binding, which it does on the first call.
    /// </summary>
    public class ServiceModelCompatibilityTests
    {
        private static readonly LauncherConfiguration _launcherConfiguration = new() { SslValidation = true };

        private static ClientConfiguration NetTcp() => new()
        {
            Url = "net.tcp://localhost:1/scu",
            UrlType = "net.tcp",
            Timeout = TimeSpan.FromSeconds(1),
            RetryCount = 1, // 0 retries means the call is never attempted
        };

        private static bool ContainsMissingMethod(Exception? exception) => exception switch
        {
            null => false,
            MissingMethodException => true,
            AggregateException aggregate => aggregate.InnerExceptions.Any(ContainsMissingMethod),
            _ => ContainsMissingMethod(exception.InnerException),
        };

        /// <summary>Nothing listens on the port, so the call is expected to fail, but not because of the binding.</summary>
        private static void AssertBindingCanBeCreated(Action call)
        {
            Exception? thrown = null;
            try
            {
                call();
            }
            catch (Exception e)
            {
                thrown = e;
            }

            ContainsMissingMethod(thrown).Should().BeFalse(thrown?.ToString());

        }

        [Fact]
        public void AtSoapNetTcpClient_ShouldBeAbleToCreateItsBinding()
        {
            AssertBindingCanBeCreated(() =>
            {
                var client = new ATSSCDClientFactory(_launcherConfiguration).CreateClient(NetTcp());
#pragma warning disable CS0618
                client.Certificate();
#pragma warning restore CS0618
            });
        }

        [Fact]
        public void DeSoapNetTcpClient_ShouldBeAbleToCreateItsBinding()
        {
            AssertBindingCanBeCreated(() => new DESSCDClientFactory(_launcherConfiguration).CreateClient(NetTcp()).GetTseInfoAsync().GetAwaiter().GetResult());
        }

        [Fact]
        public void ItSoapNetTcpClient_ShouldBeAbleToCreateItsBinding()
        {
            AssertBindingCanBeCreated(() => new ITSSCDClientFactory(_launcherConfiguration).CreateClient(NetTcp()).GetRTInfoAsync().GetAwaiter().GetResult());
        }

        [Fact]
        public void PosSoapNetTcpClient_ShouldBeAbleToCreateItsBinding()
        {
            AssertBindingCanBeCreated(() => new POSClientFactory(_launcherConfiguration).CreateClient(NetTcp()).Echo("test"));
        }
    }
}
