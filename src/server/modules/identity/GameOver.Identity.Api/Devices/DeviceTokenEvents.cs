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
        if (!TryReadFamily(principal, out var familyId))
            return null;
        if (principal.ToProviderAccount() is not { } account)
        {
            _logger.LogInformation("Device token refused: issuer or subject is missing.");
            return null;
        }

        var result = await _mediator.Send(new IdentifyDeviceQuery(account, familyId), cancellationToken);
        return result switch
        {
            IdentifiedDevice device => ToIdentity(device),
            NotFoundError or FamilyMismatchError => null,
            null => throw new UnreachableException(),
        };
    }

    private bool TryReadFamily(ClaimsPrincipal principal, out Guid familyId)
    {
        familyId = default;
        if (principal.HasForbiddenMarkers())
        {
            _logger.LogInformation("Device token refused: it carries a claim that no device access token has.");
            return false;
        }

        return TryReadFamilyClaim(principal, out familyId);
    }

    private bool TryReadFamilyClaim(ClaimsPrincipal principal, out Guid familyId)
    {
        familyId = default;
        var read = _tokens.Read(principal.Claims);
        if (read is ForeignTokenShapeError)
        {
            _logger.LogInformation("Device token refused: not the shape of a device access token.");
            return false;
        }

        if (read is FamilyClaimError)
        {
            _logger.LogWarning("Device token refused: the family claim is missing or malformed.");
            return false;
        }

        if (read is not DeviceTokenFamily family)
            throw new UnreachableException();

        familyId = family.FamilyId;
        return true;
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
