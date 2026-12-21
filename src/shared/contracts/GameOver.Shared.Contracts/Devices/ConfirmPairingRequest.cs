using System.ComponentModel.DataAnnotations;

namespace GameOver.Shared.Contracts.Devices;

public sealed record ConfirmPairingRequest(
    [property: Required] Guid FamilyId,
    [property: Required, StringLength(PairingFields.UserCodeMaxLength)] string UserCode,
    [property: Required, StringLength(PairingFields.DeviceNameMaxLength)] string Name
)
{
    public override string ToString() => $"{nameof(ConfirmPairingRequest)} {FamilyId}";
}
