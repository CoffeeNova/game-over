namespace GameOver.Server.E2ETests.Api.Models;

internal sealed record PairingIdentityResponse(
    Guid DeviceId,
    string Subject,
    string KeyId,
    Uri TokenEndpoint,
    string AssertionAudience,
    IReadOnlyList<string> Scopes
);
