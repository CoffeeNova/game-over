using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Policies.Application.Limits.Models;
using GameOver.Policies.Domain.Limits;
using GameOver.Shared.Policy.Limits;
using Mediator;

namespace GameOver.Policies.Application.Limits.SavePolicy;

public sealed record SavePolicyCommand(
    Guid ChildId,
    IReadOnlyList<string> ExpectedTags,
    DailyLimits Shared,
    IReadOnlyList<DeviceLimits> Devices
) : ICommand<SavePolicyResult>;

public sealed record PolicyChangedError : IError;

public union SavePolicyResult(ChildPolicyModel, ValidationError, NotFoundError, PolicyChangedError);
