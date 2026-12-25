namespace GameOver.Policies.Application.Limits.RemovePolicy;

internal interface IPolicyRemoval
{
    Task Remove(Guid familyId, Guid childId, CancellationToken cancellationToken);
}
