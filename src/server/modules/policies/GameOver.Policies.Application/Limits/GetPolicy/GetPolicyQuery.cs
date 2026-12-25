using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Policies.Application.Limits.Models;
using Mediator;

namespace GameOver.Policies.Application.Limits.GetPolicy;

public sealed record GetPolicyQuery(Guid ChildId) : IQuery<GetPolicyResult>;

public union GetPolicyResult(ChildPolicyModel, NotFoundError);
