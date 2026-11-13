using fiskaltrust.Api.PosSystem.Core;
using fiskaltrust.Api.PosSystem.Core.Models.ifPOS.v2;
using fiskaltrust.Api.PosSystem.Core.v2.Pay.Models;
using fiskaltrust.Api.PosSystem.Core.v2.Sign.Models;
using fiskaltrust.ifPOS.v2;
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
        public static RouteGroupBuilder MapEcho(this RouteGroupBuilder group)
        {
            _ = group.MapOperation<EchoRequest, OperationItem, EchoResponse>("Echo");
            return group;
        }

        public static RouteGroupBuilder MapSign(this RouteGroupBuilder group)
        {
            _ = group.MapOperation<ReceiptRequest, SignRequestState, ReceiptResponse>("Sign");
            return group;
        }

        public static RouteGroupBuilder MapPay(this RouteGroupBuilder group)
        {
            _ = group.MapOperation<PayRequest, PayRequestState, PayResponse>("Pay");
            return group;
        }

        public static RouteGroupBuilder MapOperation<TRequest, TPeekState, TResponse>(this RouteGroupBuilder group, string endpoint)
        {
            endpoint = endpoint[0].ToString().ToUpperInvariant() + endpoint[1..].ToLowerInvariant();

            group.MapPost($"v2/{endpoint.ToLowerInvariant()}", Handle)
                .Produces<TResponse>(statusCode: StatusCodes.Status200OK)
                .Produces<TResponse>(statusCode: StatusCodes.Status201Created)
                .Produces(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status422UnprocessableEntity);

            group.MapPost($"v2/{endpoint}Request", Handle)
                .Produces<TResponse>(statusCode: StatusCodes.Status200OK)
                .Produces<TResponse>(statusCode: StatusCodes.Status201Created)
                .Produces(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status422UnprocessableEntity);

            group.MapPost($"v2/{endpoint}Response", Handle)
                .Produces<TResponse>(statusCode: StatusCodes.Status200OK)
                .Produces(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status401Unauthorized)
                .Produces(StatusCodes.Status404NotFound);

            group.MapGet($"v2/Peek{endpoint}RequestState", Handle)
                .Produces<IEnumerable<TPeekState>>(statusCode: StatusCodes.Status200OK)
                .Produces(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status401Unauthorized);

            return group;
        }

        public static RouteGroupBuilder MapJournal(this RouteGroupBuilder group)
        {
            group.MapPost("v2/journal", Handle)
                .Produces<OperationItem>(statusCode: 202)
                .Produces(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status401Unauthorized);

            group.MapGet("v2/journal/OperationItem/{operationId}", async (HttpContext context, Guid operationId, [FromServices] PosSystemApiCore posSystemApiCore) =>
            {
                var request = await PosSystemCoreRequest.Create(context);
                request.Headers.Remove("x-operation-id");
                request.Headers.Add("x-operation-id", operationId.ToString());
                var response = await posSystemApiCore.HandleAsync(request);
                return response.ToHttpResult();
            })
                .Produces<OperationItem>(statusCode: StatusCodes.Status200OK)
                .Produces(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status401Unauthorized);

            group.MapGet("v2/PeekJournalItem/{queueId}/OperationItem/{operationId}", async (HttpContext context, Guid queueId, Guid operationId, [FromServices] PosSystemApiCore posSystemApiCore) =>
            {
                var request = await PosSystemCoreRequest.Create(context);
                request.Headers.Add("queueId", queueId.ToString());
                request.Headers.Remove("x-operation-id");
                request.Headers.Add("x-operation-id", operationId.ToString());
                var response = await posSystemApiCore.HandleAsync(request);
                return response.ToHttpResult();
            })
                .Produces<OperationItem>(statusCode: StatusCodes.Status200OK)
                .Produces(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status401Unauthorized);

            group.MapGet("v2/PeekJournalItem/{queueId}/OperationItem", async (HttpContext context, Guid queueId, [FromServices] PosSystemApiCore posSystemApiCore) =>
            {
                var request = await PosSystemCoreRequest.Create(context);
                request.Headers.Add("queueId", queueId.ToString());
                var response = await posSystemApiCore.HandleAsync(request);
                return response.ToHttpResult();
            })
                .Produces<OperationItem>(statusCode: StatusCodes.Status200OK)
                .Produces(StatusCodes.Status400BadRequest)
                .Produces(StatusCodes.Status404NotFound)
                .Produces(StatusCodes.Status401Unauthorized);

            return group;
        }

        private static async Task<IResult> Handle(HttpContext context, [FromServices] PosSystemApiCore posSystemApiCore)
        {
            var request = await PosSystemCoreRequest.Create(context);
            var response = await posSystemApiCore.HandleAsync(request);
            return response.ToHttpResult();
        }
    }
}
