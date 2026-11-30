using GameOver.BuildingBlocks.Domain.Errors;

namespace GameOver.Devices.Application.Diagnostics.Ping;

public union PingResult(Pong, PingRejectedError);

public sealed record Pong;

public sealed record PingRejectedError : IError;
