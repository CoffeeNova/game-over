namespace GameOver.Identity.Contracts.Parents;

public interface IParentProfiles
{
    // Returns one profile per known parent ID; unknown IDs are left out. Parents are not family-scoped here, so
    // callers pass only IDs taken from their own family-scoped data, never IDs supplied by a user.
    Task<IReadOnlyList<ParentProfileModel>> List(
        IReadOnlyCollection<Guid> parentIds,
        CancellationToken cancellationToken
    );
}

public sealed record ParentProfileModel(Guid ParentId, string? Login, string? VerifiedEmail)
{
    public override string ToString() => $"{nameof(ParentProfileModel)} {ParentId}";
}
