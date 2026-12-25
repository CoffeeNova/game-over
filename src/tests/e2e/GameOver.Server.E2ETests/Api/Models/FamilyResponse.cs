namespace GameOver.Server.E2ETests.Api.Models;

internal sealed record FamilyResponse(
    Guid Id,
    string Name,
    string TimeZone,
    IReadOnlyList<FamilyMemberResponse> Members,
    IReadOnlyList<FamilyChildResponse> Children
);
