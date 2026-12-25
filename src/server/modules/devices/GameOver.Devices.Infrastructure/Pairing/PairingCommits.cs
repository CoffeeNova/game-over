using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.Devices.Application;
using GameOver.Devices.Application.Pairing;
using GameOver.Devices.Infrastructure.Data;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.Devices.Infrastructure.Pairing;

internal sealed class PairingCommits : IPairingCommits
{
    private static readonly string[] _uniqueIndexes = [DeviceIdIndex];
    private readonly DevicesDbContext _database;
    private readonly IUnitOfWork _unitOfWork;

    private const string DeviceIdIndex = "ix_pairings_device_id";

    public PairingCommits(DevicesDbContext database, [FromKeyedServices(DevicesModule.Key)] IUnitOfWork unitOfWork)
    {
        _database = database;
        _unitOfWork = unitOfWork;
    }

    public async Task<PairingCommitResult> Commit(CancellationToken cancellationToken)
    {
        var saved = await _database.SaveUnlessConflict(_unitOfWork, _uniqueIndexes, cancellationToken);
        return saved switch
        {
            ChangesSaved => new PairingCommitted(),
            ConflictError => new PairingConflictError(),
            null => throw new UnreachableException(),
        };
    }
}
