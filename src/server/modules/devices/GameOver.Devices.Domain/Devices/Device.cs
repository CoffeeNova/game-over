using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.Devices.Domain.Devices;

public sealed class Device : AggregateRoot, IFamilyOwned
{
    public const int NameMaxLength = 60;

    private Device() { }

    public Guid FamilyId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public DevicePlatform Platform { get; private set; }

    public string OsVersion { get; private set; } = string.Empty;

    public string ClientVersion { get; private set; } = string.Empty;

    public DateTimeOffset CreatedAt { get; private set; }

    public static DeviceCreateResult Create(
        Guid familyId,
        string name,
        DevicePlatform platform,
        string osVersion,
        string clientVersion,
        DateTimeOffset now
    )
    {
        if (!DeviceName.IsValid(name))
            return InvalidName();
        if (ClientText.Validate(osVersion, clientVersion) is { } invalid)
            return invalid;

        return new Device
        {
            FamilyId = familyId,
            Name = name.Trim(),
            Platform = platform,
            OsVersion = osVersion,
            ClientVersion = clientVersion,
            CreatedAt = now,
        };
    }

    /// <summary>Replaces both client versions, or returns an error without changing them.</summary>
    public ValidationError? ReportClient(string osVersion, string clientVersion)
    {
        if (ClientText.Validate(osVersion, clientVersion) is { } invalid)
            return invalid;

        OsVersion = osVersion;
        ClientVersion = clientVersion;
        return null;
    }

    private static ValidationError InvalidName() =>
        new([
            $"The device name must have 1 to {NameMaxLength} characters and no control or bidirectional formatting characters.",
        ]);
}

public union DeviceCreateResult(Device, ValidationError);
