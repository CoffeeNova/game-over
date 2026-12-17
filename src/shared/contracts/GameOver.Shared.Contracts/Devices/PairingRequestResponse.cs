namespace GameOver.Shared.Contracts.Devices;

/// <param name="PairingId">The ID to use when polling for the pairing status.</param>
/// <param name="UserCode">The code to display for entry by a parent.</param>
/// <param name="ExpiresAt">The time at which the unconfirmed pairing expires.</param>
/// <param name="Interval">The polling interval in seconds.</param>
public sealed record PairingRequestResponse(Guid PairingId, string UserCode, DateTimeOffset ExpiresAt, int Interval)
{
    public override string ToString() => nameof(PairingRequestResponse);
}
