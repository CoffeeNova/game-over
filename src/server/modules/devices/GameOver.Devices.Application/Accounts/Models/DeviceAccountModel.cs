namespace GameOver.Devices.Application.Accounts.Models;

public sealed record DeviceAccountModel(Guid Id, string? DisplayName, bool IsAdmin, Guid? ChildId)
{
    // The name identifies a person: it must never reach a log.
    public override string ToString() => $"{nameof(DeviceAccountModel)} {Id}";
}
