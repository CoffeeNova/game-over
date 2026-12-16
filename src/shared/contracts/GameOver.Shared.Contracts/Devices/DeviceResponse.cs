namespace GameOver.Shared.Contracts.Devices;

public sealed record DeviceResponse(
    Guid Id,
    string Name,
    string Platform,
    string OsVersion,
    string ClientVersion,
    DateTimeOffset CreatedAt
);
