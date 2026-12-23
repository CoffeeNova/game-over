namespace GameOver.Server.E2ETests.Api.Models;

internal sealed record PairingRequestResponse(Guid PairingId, string UserCode, DateTimeOffset ExpiresAt, int Interval);
