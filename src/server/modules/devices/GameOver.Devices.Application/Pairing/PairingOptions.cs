using System.ComponentModel.DataAnnotations;

namespace GameOver.Devices.Application.Pairing;

public sealed class PairingOptions
{
    public const string SectionName = "Devices:Pairing";

    [Range(1, int.MaxValue)]
    public int MaxPending { get; init; } = 2000;
}
