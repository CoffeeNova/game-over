using GameOver.Families.Contracts.Callers;
using Microsoft.AspNetCore.Http;

namespace GameOver.Families.Api.Callers;

// Runs after authorization, so a refused request never reaches the membership query. Without a matched endpoint no
// handler runs, so the caller context stays anonymous and nothing is resolved.
internal sealed class FamilyScopeMiddleware
{
    private readonly RequestDelegate _next;

    public FamilyScopeMiddleware(RequestDelegate next) => _next = next;

    public async Task InvokeAsync(HttpContext context, ICallerResolver resolver)
    {
        if (context.GetEndpoint() is not null)
            await resolver.Resolve(context.User, context.RequestAborted);

        await _next(context);
    }
}
