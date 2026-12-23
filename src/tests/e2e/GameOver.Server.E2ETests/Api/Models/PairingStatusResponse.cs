namespace GameOver.Server.E2ETests.Api.Models;

// The API leaves out the optional fields when they have no value.
internal sealed record PairingStatusResponse(
    string Status,
    DateTimeOffset? ExpiresAt = null,
    int? Interval = null,
    PairingIdentityResponse? Identity = null
);
