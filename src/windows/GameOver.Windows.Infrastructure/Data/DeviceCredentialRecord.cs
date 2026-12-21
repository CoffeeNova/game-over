namespace GameOver.Windows.Infrastructure.Data;

internal sealed class DeviceCredentialRecord
{
    public const int SingleRowId = 1;

    public required int Id { get; init; }

    public required byte[] ProtectedKey { get; set; }

    public required DateTimeOffset WrittenAt { get; set; }
}
