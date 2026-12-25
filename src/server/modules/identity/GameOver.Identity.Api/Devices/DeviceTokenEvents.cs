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
    private readonly IMediator _mediator;
    private readonly IDeviceTokens _tokens;
    private readonly ILogger<DeviceTokenEvents> _logger;

    // One message for every refusal, so a caller cannot tell the reasons apart.
    private const string InvalidToken = "Invalid device token.";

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
        {
            _logger.LogInformation("Device token refused: it carries a claim that no device access token has.");
            return null;
        }

        if (ReadFamilyId(principal) is not { } familyId)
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

    private Guid? ReadFamilyId(ClaimsPrincipal principal)
    {
        var result = _tokens.Read(principal.Claims);
        if (result is ForeignTokenShapeError)
        {
            _logger.LogInformation("Device token refused: not the shape of a device access token.");
            return null;
        }

        if (result is FamilyClaimError)
        {
            _logger.LogWarning("Device token refused: the family claim is missing or malformed.");
            return null;
        }

        return result is DeviceTokenFamily family ? family.FamilyId : throw new UnreachableException();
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
