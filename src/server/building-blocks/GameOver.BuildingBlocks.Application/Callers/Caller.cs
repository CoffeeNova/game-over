namespace GameOver.BuildingBlocks.Application.Callers;

public closed record Caller;

public sealed record AnonymousCaller : Caller;

public sealed record ParentCaller(Guid ParentId) : Caller;

public sealed record DeviceCaller(Guid DeviceId) : Caller;

// Delivers integration events, with exactly the family of the event in scope.
public sealed record SystemCaller : Caller;
