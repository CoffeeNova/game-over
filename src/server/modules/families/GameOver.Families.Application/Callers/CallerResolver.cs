using System.Security.Claims;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.Families.Contracts.Callers;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Contracts.Parents;
using Microsoft.Extensions.Logging;

namespace GameOver.Families.Application.Callers;

internal sealed class CallerResolver : ICallerResolver
{
    private readonly IFamilyMemberships _memberships;
    private readonly ICallerContextWriter _writer;
    private readonly ILogger<CallerResolver> _logger;

    public CallerResolver(IFamilyMemberships memberships, ICallerContextWriter writer, ILogger<CallerResolver> logger)
    {
        _memberships = memberships;
        _writer = writer;
        _logger = logger;
    }

    public async Task Resolve(ClaimsPrincipal user, CancellationToken cancellationToken)
    {
        if (user is { ParentId: { } bothParent, DeviceId: { } bothDevice })
            Refuse(bothParent, bothDevice);
        else if (user.ParentId is { } parentId)
            await ResolveParent(parentId, cancellationToken);
        else if (user.DeviceId is { } deviceId)
            ResolveDevice(deviceId, user.DeviceFamilyId);
        else
            _writer.Initialize(new AnonymousCaller(), []);
    }

    private async Task ResolveParent(Guid parentId, CancellationToken cancellationToken)
    {
        var familyIds = await _memberships.ListFamilyIdsOfParent(parentId, cancellationToken);
        _writer.Initialize(new ParentCaller(parentId), familyIds);
    }

    private void ResolveDevice(Guid deviceId, Guid? familyId)
    {
        if (familyId is not { } id)
        {
            _logger.LogWarning("Device {DeviceId} has no family claim; the caller is anonymous.", deviceId);
            _writer.Initialize(new AnonymousCaller(), []);
            return;
        }

        _writer.Initialize(new DeviceCaller(deviceId), [id]);
    }

    private void Refuse(Guid parentId, Guid deviceId)
    {
        _logger.LogWarning(
            "The token carries both parent {ParentId} and device {DeviceId}; the caller is anonymous.",
            parentId,
            deviceId
        );
        _writer.Initialize(new AnonymousCaller(), []);
    }
}
