namespace GameOver.Identity.Application.Parents;

public interface IParentLogins
{
    Task Lock(ProviderAccount account, CancellationToken cancellationToken);

    Task<Guid?> FindParentId(ProviderAccount account, CancellationToken cancellationToken);

    Guid Add(ProviderAccount account, DateTimeOffset createdAt);
}
