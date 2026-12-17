using GameOver.Devices.Application.Pairing.StartPairing;
using GameOver.Devices.Infrastructure.Data;
using Mediator;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Devices.Infrastructure.Pairing;

internal sealed class StartPairingAttempt : IStartPairingAttempt
{
    private readonly IServiceScopeFactory _scopes;

    private const string UserCodeIndex = "ix_pairings_user_code";

    public StartPairingAttempt(IServiceScopeFactory scopes)
    {
        _scopes = scopes;
    }

    public async ValueTask<StartPairingAttemptResult> Run(
        StartPairingCommand command,
        CancellationToken cancellationToken
    )
    {
        await using var scope = _scopes.CreateAsyncScope();
        var mediator = scope.ServiceProvider.GetRequiredService<IMediator>();
        try
        {
            var result = await mediator.Send(command, cancellationToken);
            return new StartPairingCompleted(result);
        }
        catch (DbUpdateException exception) when (IsCodeConflict(exception))
        {
            // The failed save is an expected collision. Return a code-free result so Application can retry.
            return new PairingCodeConflictError();
        }
    }

    private static bool IsCodeConflict(DbUpdateException exception) =>
        exception.InnerException
            is PostgresException
            {
                SqlState: PostgresErrorCodes.UniqueViolation,
                SchemaName: DevicesDbContext.Schema,
                TableName: "pairings",
                ConstraintName: UserCodeIndex,
            };
}
