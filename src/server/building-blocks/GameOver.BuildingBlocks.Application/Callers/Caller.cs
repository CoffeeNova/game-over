namespace GameOver.BuildingBlocks.Application.Callers;

public closed record Caller;

public sealed record AnonymousCaller : Caller;

public sealed record ParentCaller(Guid ParentId) : Caller;

public sealed record DeviceCaller(Guid DeviceId) : Caller;

public sealed record SystemCaller : Caller;
