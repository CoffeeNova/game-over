using System.Text;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Devices;
using GameOver.Identity.Infrastructure.IdentityProvider.Zitadel.Models;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Infrastructure.IdentityProvider.Zitadel;

// A PC is a Zitadel machine user whose user ID is our device ID: a retry whose lookup missed the user (Zitadel's read
// side can lag) gets a conflict on create instead of a second user. The family is user metadata, which Zitadel puts
// into tokens with the metadata scope.
internal sealed class ZitadelMachineIdentities : IMachineIdentities
{
    private const string FamilyMetadataKey = "family_id";
    private const string MachineName = "Game Over device";
    private const string JwtAccessTokens = "ACCESS_TOKEN_TYPE_JWT";
    private const string ActiveState = "USER_STATE_ACTIVE";
    private const string InactiveState = "USER_STATE_INACTIVE";
    private const string MetadataScope = "urn:zitadel:iam:user:metadata";

    // Zitadel requires an expiry; the PC keeps its key until it is unpaired.
    private static readonly DateTimeOffset _keyExpiry = new(2099, 12, 31, 0, 0, 0, TimeSpan.Zero);

    private readonly IZitadelClient _zitadel;
    private readonly IProviderMetadata _metadata;
    private readonly IOptions<IdentityProviderOptions> _options;

    public ZitadelMachineIdentities(
        IZitadelClient zitadel,
        IProviderMetadata metadata,
        IOptions<IdentityProviderOptions> options
    )
    {
        _zitadel = zitadel;
        _metadata = metadata;
        _options = options;
    }

    public async Task<MachineUser?> FindMachineUser(Guid deviceId, CancellationToken cancellationToken)
    {
        var user = await _zitadel.GetUser(UserId(deviceId), cancellationToken);
        return user is null ? null : new MachineUser(UserId(deviceId), user.State == ActiveState);
    }

    public async Task<string> CreateMachineUser(Guid deviceId, Guid familyId, CancellationToken cancellationToken)
    {
        var userId = UserId(deviceId);
        var organizationId = await _zitadel.GetOrganizationId(cancellationToken);
        var request = new CreateUserRequest(
            organizationId,
            userId,
            userId,
            new MachineDetails(MachineName, JwtAccessTokens),
            [Family(familyId)]
        );
        if (!await _zitadel.CreateUser(request, cancellationToken))
            await SetFamily(userId, familyId, cancellationToken);
        return userId;
    }

    public Task SetFamily(string subject, Guid familyId, CancellationToken cancellationToken) =>
        _zitadel.SetUserMetadata(subject, new SetMetadataRequest([Family(familyId)]), cancellationToken);

    public async Task<string> ReplaceKey(string subject, DevicePublicKey publicKey, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(publicKey);
        foreach (var keyId in await _zitadel.ListUserKeyIds(subject, cancellationToken))
            await _zitadel.RemoveUserKey(subject, keyId, cancellationToken);

        var request = new AddKeyRequest(Encoding.ASCII.GetBytes(publicKey.Pem), _keyExpiry);
        return await _zitadel.AddUserKey(subject, request, cancellationToken);
    }

    public async Task Deactivate(string subject, CancellationToken cancellationToken)
    {
        if (await _zitadel.DeactivateUser(subject, cancellationToken))
            return;

        var user = await _zitadel.GetUser(subject, cancellationToken);
        if (user is not null && user.State != InactiveState)
            throw new InvalidOperationException("Identity provider refused to deactivate an active machine user.");
    }

    public async Task<MachineSignIn> GetSignIn(CancellationToken cancellationToken)
    {
        var configuration = await _metadata.Manager.GetConfigurationAsync(cancellationToken);
        var projectScope = $"urn:zitadel:iam:org:project:id:{_options.Value.Audience}:aud";
        return new MachineSignIn(
            new Uri(configuration.TokenEndpoint),
            configuration.Issuer,
            ["openid", projectScope, MetadataScope]
        );
    }

    private static string UserId(Guid deviceId) => deviceId.ToString("D");

    private static MetadataEntry Family(Guid familyId) =>
        new(FamilyMetadataKey, Encoding.ASCII.GetBytes(familyId.ToString("D")));
}
