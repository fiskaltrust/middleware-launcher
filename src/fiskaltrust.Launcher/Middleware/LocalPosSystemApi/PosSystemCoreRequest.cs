using fiskaltrust.Api.PosSystem.Core.Models;
using Microsoft.AspNetCore.Http;

namespace fiskaltrust.Launcher.Middleware.LocalPosSystemApi
{
    public static class PosSystemCoreRequest
    {
        public static async Task<PosSystemApiRequest> Create(HttpContext context)
        {
            var rawBody = string.Empty;
            if (context.Request.Body != null && context.Request.Body.CanRead)
            {
                using var streamReader = new StreamReader(context.Request.Body);
                rawBody = await streamReader.ReadToEndAsync();
            }

            return new PosSystemApiRequest
            {
                Body = rawBody,
                Headers = context.Request.Headers.ToDictionary(x => x.Key, x => x.Value.ToString(), StringComparer.OrdinalIgnoreCase),
                Method = context.Request.Method,
                PathAndQuery = context.Request.Path + context.Request.QueryString
            };
        }
    }
}
