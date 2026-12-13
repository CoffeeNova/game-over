namespace GameOver.Families.Application.Callers;

public interface ICallerResolver
{
    Task Resolve(CallerClaims claims, CancellationToken cancellationToken);
}
