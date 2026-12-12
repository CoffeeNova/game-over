using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.Devices.Application.Diagnostics.Ping;

public union PingResult(Pong, PingRejectedError);

public sealed record Pong;

public sealed record PingRejectedError : IError;
