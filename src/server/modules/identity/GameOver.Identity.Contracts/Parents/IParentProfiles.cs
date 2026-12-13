namespace GameOver.Identity.Contracts.Parents;

public interface IParentProfiles
{
    // Returns one profile per known parent ID; unknown IDs are left out.
    Task<IReadOnlyList<ParentProfileModel>> List(
        IReadOnlyCollection<Guid> parentIds,
        CancellationToken cancellationToken
    );
}

public sealed record ParentProfileModel(Guid ParentId, string? Login, string? Email)
{
    public override string ToString() => $"{nameof(ParentProfileModel)} {ParentId}";
}
