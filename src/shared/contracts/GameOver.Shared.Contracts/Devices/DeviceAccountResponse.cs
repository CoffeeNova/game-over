namespace GameOver.Shared.Contracts.Devices;

public sealed record DeviceAccountResponse(Guid Id, string? DisplayName, bool IsAdmin, Guid? ChildId)
{
    // The name identifies a person: it must never reach a log.
    public override string ToString() => $"{nameof(DeviceAccountResponse)} {Id}";
}
