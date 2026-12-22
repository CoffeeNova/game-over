using System.Diagnostics;
using GameOver.Windows.Application.Data;
using GameOver.Windows.Domain.Credentials;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Credentials;

internal sealed class DeviceCredentials : IDeviceCredentials
{
    private readonly ICredentialProtection _protection;
    private readonly IRepository<StoredDeviceCredential> _credentials;
    private readonly TimeProvider _time;
    private readonly ILogger<DeviceCredentials> _logger;

    public DeviceCredentials(
        ICredentialProtection protection,
        IRepository<StoredDeviceCredential> credentials,
        TimeProvider time,
        ILogger<DeviceCredentials> logger
    )
    {
        _protection = protection;
        _credentials = credentials;
        _time = time;
        _logger = logger;
    }

    public async Task Save(DeviceCredential credential, CancellationToken cancellationToken)
    {
        var protectedKey = _protection.Protect(credential.PrivateKeyPkcs8);
        var stored = await FindStored(cancellationToken);
        if (stored is null)
            _credentials.Add(new StoredDeviceCredential(protectedKey, _time.GetUtcNow()));
        else
            stored.Replace(protectedKey, _time.GetUtcNow());
    }

    public async Task<LoadDeviceCredentialResult> Load(CancellationToken cancellationToken)
    {
        var stored = await FindStored(cancellationToken);
        if (stored is null)
            return new DeviceNotPaired();

        return _protection.Unprotect(stored.ProtectedKey) switch
        {
            byte[] secret => new DeviceCredential(secret),
            CredentialUnreadableError => NotPairedBecauseUnreadable(),
            null => throw new UnreachableException(),
        };
    }

    private Task<StoredDeviceCredential?> FindStored(CancellationToken cancellationToken) =>
        _credentials.GetById(StoredDeviceCredential.SingleId, cancellationToken);

    // The blob, the key, and the exception text stay out of the log.
    private DeviceNotPaired NotPairedBecauseUnreadable()
    {
        _logger.LogWarning("Device credential cannot be decrypted; the device is treated as not paired.");
        return new DeviceNotPaired();
    }
}
