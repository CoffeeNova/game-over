using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.Devices.Domain.Devices;

public sealed class Device : AggregateRoot, IFamilyOwned, IAuditable
{
    public const int NameMaxLength = 60;

    private Device() { }

    public Guid FamilyId { get; private set; }

    public string Name { get; private set; } = string.Empty;

    public DevicePlatform Platform { get; private set; }

    public string OsVersion { get; private set; } = string.Empty;

    public string ClientVersion { get; private set; } = string.Empty;

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset CreatedAt { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset UpdatedAt { get; private set; }

    public static DeviceCreateResult Create(
        Guid deviceId,
        Guid familyId,
        string name,
        DevicePlatform platform,
        string osVersion,
        string clientVersion
    )
    {
        if (!DeviceName.IsValid(name))
            return InvalidName();
        if (ClientVersions.Validate(osVersion, clientVersion) is ValidationError invalid)
            return invalid;

        return new Device
        {
            Id = deviceId,
            FamilyId = familyId,
            Name = name.Trim(),
            Platform = platform,
            OsVersion = osVersion,
            ClientVersion = clientVersion,
        };
    }

    /// <summary>Replaces both client versions, or returns an error without changing them.</summary>
    public ReportClientOutcome ReportClient(string osVersion, string clientVersion)
    {
        if (ClientVersions.Validate(osVersion, clientVersion) is ValidationError invalid)
            return invalid;

        OsVersion = osVersion;
        ClientVersion = clientVersion;
        return new ClientVersionsReplaced();
    }

    private static ValidationError InvalidName() =>
        new([
            $"The device name must have 1 to {NameMaxLength} characters and no control, invisible formatting, or line separator characters.",
        ]);
}

public union DeviceCreateResult(Device, ValidationError);

public sealed record ClientVersionsReplaced;

public union ReportClientOutcome(ClientVersionsReplaced, ValidationError);
