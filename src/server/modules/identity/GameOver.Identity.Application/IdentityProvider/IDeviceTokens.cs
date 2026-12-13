using System.Security.Claims;
using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Identity.Application.IdentityProvider;

// Which tokens a PC gets and how they carry the family is provider knowledge (ADR-0024): Zitadel issues a JWT profile
// grant token with client_id equal to sub, another provider issues client credentials tokens differently.
public interface IDeviceTokens
{
    ReadDeviceTokenResult Read(IEnumerable<Claim> claims);
}

public sealed record DeviceTokenFamily(Guid FamilyId)
{
    public override string ToString() => nameof(DeviceTokenFamily);
}

public sealed record ForeignTokenShapeError : IError;

public sealed record FamilyClaimError : IError;

public union ReadDeviceTokenResult(DeviceTokenFamily, ForeignTokenShapeError, FamilyClaimError);
