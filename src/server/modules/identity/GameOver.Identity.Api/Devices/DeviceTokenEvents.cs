using System.Diagnostics;
using System.Security.Claims;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Api.Authentication;
using GameOver.Identity.Application.Devices.IdentifyDevice;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using Mediator;
using Microsoft.AspNetCore.Authentication.JwtBearer;
using Microsoft.Extensions.Logging;

namespace GameOver.Identity.Api.Devices;

internal sealed class DeviceTokenEvents : ProviderTokenEvents
{
    // One message for every refusal, so a caller cannot tell the reasons apart.
    private const string InvalidToken = "Invalid device token.";

    private readonly IMediator _mediator;
    private readonly IDeviceTokens _tokens;
    private readonly ILogger<DeviceTokenEvents> _logger;

    public DeviceTokenEvents(
        IMediator mediator,
        IProviderAvailability availability,
        IDeviceTokens tokens,
        ILogger<DeviceTokenEvents> logger
    )
        : base(availability)
    {
        _mediator = mediator;
        _tokens = tokens;
        _logger = logger;
    }

    public override async Task TokenValidated(TokenValidatedContext context)
    {
        var principal = context.Principal ?? throw new InvalidOperationException("Validated principal is missing.");
        principal.RemoveInternalClaims();
        var identity = await Identify(principal, context.HttpContext.RequestAborted);
        if (identity is null)
        {
            context.Fail(InvalidToken);
            return;
        }

        principal.AddIdentity(identity);
    }

    private async Task<ClaimsIdentity?> Identify(ClaimsPrincipal principal, CancellationToken cancellationToken)
    {
        if (principal.HasForbiddenMarkers())
            return RefuseMarkers();
        if (ReadFamily(principal) is not { } familyId)
            return null;
        if (principal.ToProviderAccount() is not { } account)
            return RefuseAccount();

        var result = await _mediator.Send(new IdentifyDeviceQuery(account, familyId), cancellationToken);
        return result switch
        {
            IdentifiedDevice device => ToIdentity(device),
            NotFoundError or FamilyMismatchError => null,
            null => throw new UnreachableException(),
        };
    }

    private Guid? ReadFamily(ClaimsPrincipal principal) =>
        _tokens.Read(principal.Claims) switch
        {
            DeviceTokenFamily family => family.FamilyId,
            ForeignTokenShapeError => RefuseShape(),
            FamilyClaimError => RefuseFamilyClaim(),
            null => throw new UnreachableException(),
        };

    private ClaimsIdentity? RefuseMarkers()
    {
        _logger.LogInformation("Device token refused: it carries a claim that no device access token has.");
        return null;
    }

    private ClaimsIdentity? RefuseAccount()
    {
        _logger.LogInformation("Device token refused: issuer or subject is missing.");
        return null;
    }

    private Guid? RefuseShape()
    {
        _logger.LogInformation("Device token refused: not the shape of a device access token.");
        return null;
    }

    private Guid? RefuseFamilyClaim()
    {
        _logger.LogWarning("Device token refused: the family claim is missing or malformed.");
        return null;
    }

    private static ClaimsIdentity ToIdentity(IdentifiedDevice device) =>
        new(
            [
                new Claim(DeviceClaims.DeviceId, device.DeviceId.ToString()),
                new Claim(DeviceClaims.FamilyId, device.FamilyId.ToString()),
            ],
            DeviceClaims.IdentityType
        );
}
