using Mediator;

namespace GameOver.Devices.Application.Diagnostics.Ping;

/// <summary>
/// Sample command that proves the Mediator pipeline across module assemblies (E01-F01-S02). Remove with the first real
/// Devices slice.
/// </summary>
public sealed record PingCommand(bool Reject) : ICommand<PingResult>;
