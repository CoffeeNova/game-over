using System.ComponentModel.DataAnnotations;
using System.Text.Json.Serialization;

namespace GameOver.Shared.Contracts.Devices;

public sealed record ReportAccountsRequest(
    [property: Required, MinLength(1), MaxLength(AccountFields.MaxAccounts)] IReadOnlyList<ReportedAccount> Accounts
)
{
    // The accounts identify people: they must never reach a log.
    public override string ToString() => nameof(ReportAccountsRequest);
}

// IsAdmin is required in the JSON: a silent false would hide an administrator.
public sealed record ReportedAccount(
    [property: Required] string Sid,
    string? DisplayName,
    [property: JsonRequired] bool IsAdmin
)
{
    public override string ToString() => nameof(ReportedAccount);
}
