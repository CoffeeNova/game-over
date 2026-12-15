namespace GameOver.Shared.Contracts.Families;

public sealed record FamilyResponse(
    Guid Id,
    string Name,
    string TimeZone,
    IReadOnlyList<FamilyMemberResponse> Members,
    IReadOnlyList<FamilyChildResponse> Children
);

public sealed record FamilyMemberResponse(Guid ParentId, string Role, string? Login, string? Email);

public sealed record FamilyChildResponse(Guid Id, string DisplayName, string? Avatar = null);
