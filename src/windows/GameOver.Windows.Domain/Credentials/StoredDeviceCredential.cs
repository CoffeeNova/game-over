namespace GameOver.Windows.Domain.Credentials;

public sealed class StoredDeviceCredential : AggregateRoot
{
    // A PC has one credential. With a fixed ID the primary key rejects a second row.
    public static readonly Guid SingleId = new("00000000-0000-0000-0000-000000000001");

    public StoredDeviceCredential(byte[] protectedKey, DateTimeOffset writtenAt)
    {
        Id = SingleId;
        ProtectedKey = protectedKey;
        WrittenAt = writtenAt;
    }

    public byte[] ProtectedKey { get; private set; }

    public DateTimeOffset WrittenAt { get; private set; }

    public void Replace(byte[] protectedKey, DateTimeOffset writtenAt)
    {
        ProtectedKey = protectedKey;
        WrittenAt = writtenAt;
    }
}
