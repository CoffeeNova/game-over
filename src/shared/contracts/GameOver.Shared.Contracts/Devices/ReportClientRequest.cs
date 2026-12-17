using System.ComponentModel.DataAnnotations;

namespace GameOver.Shared.Contracts.Devices;

public sealed record ReportClientRequest(
    [property: Required, StringLength(100, MinimumLength = 1), RegularExpression(ReportClientRequest.Pattern)]
        string OsVersion,
    [property: Required, StringLength(50, MinimumLength = 1), RegularExpression(ReportClientRequest.Pattern)]
        string ClientVersion
)
{
    private const string Pattern = "^[0-9A-Za-z .()_+-]+$";
}
