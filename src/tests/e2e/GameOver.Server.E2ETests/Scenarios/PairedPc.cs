using GameOver.Server.E2ETests.Api.Models;
using GameOver.Server.E2ETests.Devices;

namespace GameOver.Server.E2ETests.Scenarios;

internal sealed record PairedPc(Guid DeviceId, PairingIdentityResponse Identity, SimulatedPc Pc);
