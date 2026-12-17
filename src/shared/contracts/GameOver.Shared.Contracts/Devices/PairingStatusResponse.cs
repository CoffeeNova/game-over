using System.Text.Json.Serialization;

namespace GameOver.Shared.Contracts.Devices;

/// <summary>
/// Pending requests include their expiry and polling interval in seconds. Paired requests include identity information.
/// </summary>
public sealed record PairingStatusResponse(
    PairingRequestStatus Status,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] DateTimeOffset? ExpiresAt = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] int? Interval = null,
    [property: JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)] PairingIdentityResponse? Identity = null
);
