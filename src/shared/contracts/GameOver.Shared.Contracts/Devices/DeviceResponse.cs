namespace GameOver.Shared.Contracts.Devices;

/// <summary>A device's current registry information.</summary>
public sealed record DeviceResponse(
    Guid Id,
    string Name,
    string Platform,
    string OsVersion,
    string ClientVersion,
    DateTimeOffset CreatedAt
);
