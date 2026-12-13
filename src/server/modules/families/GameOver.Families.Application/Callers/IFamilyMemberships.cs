namespace GameOver.Families.Application.Callers;

public interface IFamilyMemberships
{
    Task<IReadOnlyList<Guid>> ListFamilyIdsOfParent(Guid parentId, CancellationToken cancellationToken);
}
