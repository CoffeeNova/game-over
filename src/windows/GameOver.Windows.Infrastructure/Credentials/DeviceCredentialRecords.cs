using GameOver.Windows.Application.Credentials;
using GameOver.Windows.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.Windows.Infrastructure.Credentials;

internal sealed class DeviceCredentialRecords : IDeviceCredentialRecords
{
    private readonly IDbContextFactory<LocalDbContext> _factory;
    private readonly TimeProvider _time;

    public DeviceCredentialRecords(IDbContextFactory<LocalDbContext> factory, TimeProvider time)
    {
        _factory = factory;
        _time = time;
    }

    public async Task<byte[]?> Read(CancellationToken cancellationToken)
    {
        await using var context = await _factory.CreateDbContextAsync(cancellationToken);
        var record = await context
            .DeviceCredentials.AsNoTracking()
            .SingleOrDefaultAsync(row => row.Id == DeviceCredentialRecord.SingleRowId, cancellationToken);
        return record?.ProtectedKey;
    }

    public async Task Write(byte[] protectedKey, CancellationToken cancellationToken)
    {
        await using var context = await _factory.CreateDbContextAsync(cancellationToken);
        var record = await context.DeviceCredentials.SingleOrDefaultAsync(
            row => row.Id == DeviceCredentialRecord.SingleRowId,
            cancellationToken
        );
        if (record is null)
            context.DeviceCredentials.Add(NewRecord(protectedKey));
        else
            Update(record, protectedKey);

        await context.SaveChangesAsync(cancellationToken);
    }

    private DeviceCredentialRecord NewRecord(byte[] protectedKey) =>
        new()
        {
            Id = DeviceCredentialRecord.SingleRowId,
            ProtectedKey = protectedKey,
            WrittenAt = _time.GetUtcNow(),
        };

    private void Update(DeviceCredentialRecord record, byte[] protectedKey)
    {
        record.ProtectedKey = protectedKey;
        record.WrittenAt = _time.GetUtcNow();
    }
}
