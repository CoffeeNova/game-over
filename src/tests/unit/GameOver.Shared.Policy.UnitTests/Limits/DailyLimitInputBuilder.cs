using GameOver.Shared.Policy.Limits;

namespace GameOver.Shared.Policy.UnitTests.Limits;

// Defaults: zone Europe/Berlin, Monday 2027-01-04 12:00 local, evaluated PC Laptop, both limits unlimited.
internal sealed class DailyLimitInputBuilder
{
    private readonly List<DeviceUsage> _usage = [];
    private readonly List<GrantedTime> _grants = [];
    private DailyLimits _device = DailyLimits.Unlimited;
    private DailyLimits _shared = DailyLimits.Unlimited;
    private DateTimeOffset _now = new(2027, 1, 4, 11, 0, 0, TimeSpan.Zero);
    private string _timeZoneId = "Europe/Berlin";

    public static Guid Laptop { get; } = Guid.Parse("0196f1a0-0000-7000-8000-000000000001");

    public static Guid Desktop { get; } = Guid.Parse("0196f1a0-0000-7000-8000-000000000002");

    public DailyLimitInputBuilder WithDeviceLimit(int? minutes) => WithDeviceLimits(EveryDay(minutes));

    public DailyLimitInputBuilder WithDeviceLimits(DailyLimits limits)
    {
        _device = limits;
        return this;
    }

    public DailyLimitInputBuilder WithSharedLimit(int? minutes)
    {
        _shared = EveryDay(minutes);
        return this;
    }

    public DailyLimitInputBuilder WithUsage(Guid deviceId, long seconds)
    {
        _usage.Add(new DeviceUsage(deviceId, seconds));
        return this;
    }

    public DailyLimitInputBuilder WithGrant(int minutes, Guid? deviceId)
    {
        _grants.Add(new GrantedTime(minutes, deviceId));
        return this;
    }

    public DailyLimitInputBuilder At(DateTimeOffset now)
    {
        _now = now;
        return this;
    }

    public DailyLimitInputBuilder InZone(string timeZoneId)
    {
        _timeZoneId = timeZoneId;
        return this;
    }

    public DailyLimitInput Build() =>
        new()
        {
            Policy = new DailyLimitPolicy(_device, _shared),
            DeviceId = Laptop,
            Usage = [.. _usage],
            Grants = [.. _grants],
            Now = _now,
            TimeZoneId = _timeZoneId,
        };

    public DailyLimitEvaluation Evaluate() =>
        DailyLimitEngine.Evaluate(Build()).Value.ShouldBeOfType<DailyLimitEvaluation>();

    private static DailyLimits EveryDay(int? minutes) =>
        DailyLimits.Create(minutes, minutes, minutes, minutes, minutes, minutes, minutes);
}
