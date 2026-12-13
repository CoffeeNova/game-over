using System.Security.Claims;

namespace GameOver.Families.Contracts.Callers;

public interface ICallerResolver
{
    Task Resolve(ClaimsPrincipal user, CancellationToken cancellationToken);
}
