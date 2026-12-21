using GameOver.BuildingBlocks.Application.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.Devices.Infrastructure.Pairing;

internal sealed class PairingCommits : IPairingCommits
{
    private const string DeviceIdIndex = "device_id";

    private readonly DevicesDbContext _database;
    private readonly IUnitOfWork _unitOfWork;

    public PairingCommits(DevicesDbContext database, [FromKeyedServices(DevicesModule.Key)] IUnitOfWork unitOfWork)
    {
        _database = database;
        _unitOfWork = unitOfWork;
    }

    public async Task<PairingCommitResult> Commit(CancellationToken cancellationToken)
    {
        try
        {
            await _unitOfWork.SaveChanges(cancellationToken);
            return new PairingCommitted();
        }
        catch (Exception exception) when (IsConflict(exception))
        {
            _database.ChangeTracker.Clear();
            return new PairingConflictError();
        }
        catch
        {
            _database.ChangeTracker.Clear();
            throw;
        }
    }

    private static bool IsConflict(Exception exception) =>
        exception is DbUpdateConcurrencyException
        || exception
            is DbUpdateException
            {
                InnerException: PostgresException
                {
                    SqlState: PostgresErrorCodes.UniqueViolation,
                    ConstraintName: { } name
                }
            }
            && name.Contains(DeviceIdIndex, StringComparison.Ordinal);
}
