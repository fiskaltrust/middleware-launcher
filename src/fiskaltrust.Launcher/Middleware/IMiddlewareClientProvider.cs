using fiskaltrust.Api.PosSystem.Core.Interfaces;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// Gives access to the client of the queue once the packages of the cashbox are started.
    /// The host constructs all hosted services before it starts the first one, so consumers must not read <see cref="Client"/>
    /// in their constructor, but in their <c>StartAsync</c> (they are started after the <see cref="MiddlewareProvider"/>).
    /// </summary>
    public interface IMiddlewareClientProvider
    {
        /// <summary>The client of the queue. Throws <see cref="InvalidOperationException"/> as long as the packages are not started.</summary>
        IMiddlewareClient Client { get; }
    }
}
