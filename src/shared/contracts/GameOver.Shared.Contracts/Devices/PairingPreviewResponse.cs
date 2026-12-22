namespace GameOver.Shared.Contracts.Devices;

public sealed record PairingPreviewResponse(string OsVersion, string ClientVersion, DateTimeOffset StartedAt);
