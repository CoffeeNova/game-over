namespace GameOver.Windows.Application.Credentials;

public sealed record DeviceCredential(byte[] PrivateKeyPkcs8);

public sealed record DeviceNotPaired;

public sealed record CredentialUnreadableError;

public union UnprotectResult(byte[], CredentialUnreadableError);

public union LoadDeviceCredentialResult(DeviceCredential, DeviceNotPaired);
