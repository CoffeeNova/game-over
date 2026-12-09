using System.Diagnostics;
using GameOver.BuildingBlocks.Contracts.Localization;
using GameOver.Identity.Application.Registration.RegisterParent;
using GameOver.Shared.Contracts.Identity.Registration;
using Mediator;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Api.Registration;

internal static class RegistrationEndpoints
{
    private const string Tag = "Registration";
    private const string PasswordField = "password";

    extension(RouteGroupBuilder group)
    {
        public RouteGroupBuilder MapRegistrationEndpoints()
        {
            group.MapPost("/registrations", Register).AllowAnonymous().ProducesValidationProblem().WithTags(Tag);
            return group;
        }
    }

    private static async Task<Results<Accepted, ValidationProblem>> Register(
        RegisterParentRequest request,
        IMediator mediator,
        TimeProvider timeProvider,
        IOptions<RegistrationOptions> options,
        HttpContext httpContext,
        CancellationToken cancellationToken
    )
    {
        var start = timeProvider.GetTimestamp();
        var acceptLanguage = httpContext.Request.Headers.AcceptLanguage.ToString();
        var locale = Locale.FromRequest(request.Locale, acceptLanguage);
        var command = new RegisterParentCommand(request.Email, request.Password, locale);
        var result = await mediator.Send(command, cancellationToken);
        return result switch
        {
            RegistrationAccepted => await Accept(timeProvider, start, options.Value, cancellationToken),
            PasswordRejectedError rejected => Rejected(rejected),
            null => throw new UnreachableException(),
        };
    }

    // The wait is here, not in the handler, so that it also covers the commit.
    private static async Task<Accepted> Accept(
        TimeProvider timeProvider,
        long start,
        RegistrationOptions options,
        CancellationToken cancellationToken
    )
    {
        var remaining = options.MinimumResponseTime - timeProvider.GetElapsedTime(start);
        if (remaining > TimeSpan.Zero)
            await Task.Delay(remaining, timeProvider, cancellationToken);

        return TypedResults.Accepted((string?)null);
    }

    private static ValidationProblem Rejected(PasswordRejectedError rejected) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [PasswordField] = [.. rejected.Codes] });
}
