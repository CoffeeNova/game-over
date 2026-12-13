using GameOver.Families.Application.Callers;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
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
            await resolver.Resolve(ClaimsOf(context), context.RequestAborted);

        await _next(context);
    }

    private static CallerClaims ClaimsOf(HttpContext context)
    {
        var user = context.User;
        return new CallerClaims(user.ParentId, user.DeviceId, user.DeviceFamilyId);
    }
}
