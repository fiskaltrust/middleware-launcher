using System.IO.Pipelines;
using System.Net.Mime;
using fiskaltrust.Middleware.Localization.v2.Interface;

namespace fiskaltrust.Launcher.Middleware
{
    /// <summary>
    /// The v2 counterpart of <see cref="ifPOS.v1.IPOS"/>: the sign, echo and journal entry points of a v2 queue,
    /// which exchange their requests and responses as json strings.
    /// </summary>
    public sealed class POSV2
    {
        public Func<string, Task<string>> Sign { get; init; }
        public Func<string, Task<string>> Echo { get; init; }
        public Func<string, Task<(ContentType contentType, PipeReader reader)>> Journal { get; init; }

        public POSV2(IV2QueueBootstrapper queue)
        {
            Sign = queue.RegisterForSign();
            Echo = queue.RegisterForEcho();
            Journal = queue.RegisterForJournal();
        }
    }
}
