using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Devices.Application.Pairing;

// The one answer for every code this caller may not use, so the response never tells whether a code exists.
public sealed record PairingCodeError : IError;
