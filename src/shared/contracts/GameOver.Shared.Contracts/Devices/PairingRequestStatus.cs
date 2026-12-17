using System.Text.Json.Serialization;

namespace GameOver.Shared.Contracts.Devices;

/// <summary>The status of an existing pairing request on the wire.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<PairingRequestStatus>))]
public enum PairingRequestStatus
{
    [JsonStringEnumMemberName("pending")]
    Pending,

    [JsonStringEnumMemberName("expired")]
    Expired,

    [JsonStringEnumMemberName("paired")]
    Paired,
}
