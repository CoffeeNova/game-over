namespace GameOver.Server.E2ETests.Api.Models;

internal sealed record FamilyMemberResponse(Guid ParentId, string Role, string? Login, string? Email)
{
    // Holds an email.
    public override string ToString() => nameof(FamilyMemberResponse);
}
