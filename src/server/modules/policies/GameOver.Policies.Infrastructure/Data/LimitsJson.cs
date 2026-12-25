using System.Text.Json;
using System.Text.Json.Serialization;
using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Policy.Limits;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace GameOver.Policies.Infrastructure.Data;

// The property names are a stored contract: new properties are added, existing ones never renamed.
internal static class LimitsJson
{
    public static ValueConverter<DailyLimits, string> LimitsConverter { get; } =
        new(limits => Write(limits), json => Read(json));

    public static ValueConverter<IReadOnlyList<DeviceLimits>, string> DevicesConverter { get; } =
        new(devices => WriteDevices(devices), json => ReadDevices(json));

    public static ValueComparer<IReadOnlyList<DeviceLimits>> DevicesComparer { get; } =
        new(
            (left, right) => left!.SequenceEqual(right!),
            devices => devices.Aggregate(0, (hash, device) => HashCode.Combine(hash, device)),
            devices => devices.ToList()
        );

    private static string Write(DailyLimits limits) => JsonSerializer.Serialize(Stored(limits));

    private static DailyLimits Read(string json) => Restore(JsonSerializer.Deserialize<StoredLimits>(json)!);

    private static string WriteDevices(IReadOnlyList<DeviceLimits> devices) =>
        JsonSerializer.Serialize(devices.Select(device => new StoredDevice(device.DeviceId, Stored(device.Limits))));

    private static IReadOnlyList<DeviceLimits> ReadDevices(string json) =>
        [
            .. JsonSerializer
                .Deserialize<List<StoredDevice>>(json)!
                .Select(device => new DeviceLimits(device.DeviceId, Restore(device.Limits))),
        ];

    private static StoredLimits Stored(DailyLimits limits) =>
        new(
            limits.For(DayOfWeek.Monday),
            limits.For(DayOfWeek.Tuesday),
            limits.For(DayOfWeek.Wednesday),
            limits.For(DayOfWeek.Thursday),
            limits.For(DayOfWeek.Friday),
            limits.For(DayOfWeek.Saturday),
            limits.For(DayOfWeek.Sunday)
        );

    private static DailyLimits Restore(StoredLimits stored) =>
        DailyLimits.Create(
            monday: stored.Monday,
            tuesday: stored.Tuesday,
            wednesday: stored.Wednesday,
            thursday: stored.Thursday,
            friday: stored.Friday,
            saturday: stored.Saturday,
            sunday: stored.Sunday
        );

    private sealed record StoredLimits(
        [property: JsonPropertyName("monday")] int? Monday,
        [property: JsonPropertyName("tuesday")] int? Tuesday,
        [property: JsonPropertyName("wednesday")] int? Wednesday,
        [property: JsonPropertyName("thursday")] int? Thursday,
        [property: JsonPropertyName("friday")] int? Friday,
        [property: JsonPropertyName("saturday")] int? Saturday,
        [property: JsonPropertyName("sunday")] int? Sunday
    );

    private sealed record StoredDevice(
        [property: JsonPropertyName("deviceId")] Guid DeviceId,
        [property: JsonPropertyName("limits")] StoredLimits Limits
    );
}
