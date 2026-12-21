using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace GameOver.Windows.Application.Credentials;

internal sealed class DeviceCredentials : IDeviceCredentials
{
    private readonly ICredentialProtection _protection;
    private readonly IDeviceCredentialRecords _records;
    private readonly ILogger<DeviceCredentials> _logger;

    public DeviceCredentials(
        ICredentialProtection protection,
        IDeviceCredentialRecords records,
        ILogger<DeviceCredentials> logger
    )
    {
        _protection = protection;
        _records = records;
        _logger = logger;
    }

    public Task Save(DeviceCredential credential, CancellationToken cancellationToken) =>
        _records.Write(_protection.Protect(credential.PrivateKeyPkcs8), cancellationToken);

    public async Task<LoadDeviceCredentialResult> Load(CancellationToken cancellationToken)
    {
        var blob = await _records.Read(cancellationToken);
        if (blob is null)
            return new DeviceNotPaired();

        return _protection.Unprotect(blob) switch
        {
            byte[] secret => new DeviceCredential(secret),
            CredentialUnreadableError => NotPairedBecauseUnreadable(),
            null => throw new UnreachableException(),
        };
    }

    // The blob, the key, and the exception text stay out of the log.
    private DeviceNotPaired NotPairedBecauseUnreadable()
    {
        _logger.LogWarning("Device credential cannot be decrypted; the device is treated as not paired.");
        return new DeviceNotPaired();
    }
}
