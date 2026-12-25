using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Devices.Contracts.Accounts;
using GameOver.Families.Contracts.Children;
using GameOver.Policies.Application.Limits.Models;
using GameOver.Policies.Domain.Limits;
using Mediator;

namespace GameOver.Policies.Application.Limits.GetPolicy;

public sealed class GetPolicyHandler : IQueryHandler<GetPolicyQuery, GetPolicyResult>
{
    private readonly IChildProfiles _children;
    private readonly IChildDevices _devices;
    private readonly IReadRepository<ChildPolicy> _policies;

    public GetPolicyHandler(IChildProfiles children, IChildDevices devices, IReadRepository<ChildPolicy> policies)
    {
        _children = children;
        _devices = devices;
        _policies = policies;
    }

    public async ValueTask<GetPolicyResult> Handle(GetPolicyQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);
        if (await _children.FindFamily(query.ChildId, cancellationToken) is not { } familyId)
            return new NotFoundError();

        // The policy first, then the PCs, in the same order as a save.
        var policy =
            await _policies.FirstOrDefault(new PolicyOfChild(familyId, query.ChildId), cancellationToken)
            ?? ChildPolicy.Create(familyId, query.ChildId);
        var deviceIds = await _devices.List(familyId, query.ChildId, cancellationToken);
        return ChildPolicyModel.Of(policy, deviceIds);
    }
}
