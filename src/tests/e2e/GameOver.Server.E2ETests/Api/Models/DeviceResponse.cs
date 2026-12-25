namespace GameOver.Server.E2ETests.Api.Models;

internal sealed record DeviceResponse(
    Guid Id,
    string Name,
    string Platform,
    string OsVersion,
    string ClientVersion,
    DateTimeOffset CreatedAt
);
