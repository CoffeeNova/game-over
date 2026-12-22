namespace GameOver.Devices.Domain.Accounts;

public sealed record AccountReport(string Sid, string? DisplayName, bool IsAdmin)
{
    // A SID and a name identify a person: they must never reach a log.
    public override string ToString() => nameof(AccountReport);
}
