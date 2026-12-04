using fiskaltrust.Api.PosSystem.Core;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Routing;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    /// <summary>
    /// The endpoints the local PosSystem API serves itself. All of them are handed to the <see cref="PosSystemApiCore"/>,
    /// which picks the operation by the path.
    /// </summary>
    public static class PosSystemApiEndpoints
    {
        public static void MapPosSystemApi(this IEndpointRouteBuilder app)
        {
            foreach (var operation in new[] { "Echo", "Sign", "Pay" })
            {
                app.MapPost($"v2/{operation.ToLowerInvariant()}", Handle);
                app.MapPost($"v2/{operation}Request", Handle);
                app.MapPost($"v2/{operation}Response", Handle);
                app.MapGet($"v2/Peek{operation}RequestState", Handle);
            }

            app.MapPost("v2/journal", Handle);
            app.MapGet("v2/journal/OperationItem/{operationId}", (HttpContext context, Guid operationId, [FromServices] PosSystemApiCore core) =>
                HandleWith(context, core, ("x-operation-id", operationId)));
            app.MapGet("v2/PeekJournalItem/{queueId}/OperationItem/{operationId}", (HttpContext context, Guid queueId, Guid operationId, [FromServices] PosSystemApiCore core) =>
                HandleWith(context, core, ("queueId", queueId), ("x-operation-id", operationId)));
            app.MapGet("v2/PeekJournalItem/{queueId}/OperationItem", (HttpContext context, Guid queueId, [FromServices] PosSystemApiCore core) =>
                HandleWith(context, core, ("queueId", queueId)));
        }

        private static Task<IResult> Handle(HttpContext context, [FromServices] PosSystemApiCore core) => HandleWith(context, core);

        /// <summary>Hands the request to the core, with the values taken from the route as headers (they replace what the client sent).</summary>
        private static async Task<IResult> HandleWith(HttpContext context, PosSystemApiCore core, params (string Name, Guid Value)[] headers)
        {
            var request = await PosSystemCoreRequest.Create(context);
            foreach (var (name, value) in headers)
            {
                request.Headers[name] = value.ToString();
            }

            var response = await core.HandleAsync(request);
            return response.ToHttpResult();
        }
    }
}
