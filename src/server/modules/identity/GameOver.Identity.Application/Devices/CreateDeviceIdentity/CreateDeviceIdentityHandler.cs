using System.Diagnostics;
using GameOver.BuildingBlocks.Application.Data;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Contracts.Devices;
using GameOver.Identity.Domain.Devices;
using Mediator;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GameOver.Identity.Application.Devices.CreateDeviceIdentity;

// The lock serializes retries for one device, so two of them cannot both create a machine user. Provider calls run
// before the row is stored; a failure leaves no row, and the retry finds the machine user by the device ID. The lock
// holds a database connection while the provider calls run, each with the API client's retries: acceptable while
// pairing is rare, to be revisited when pairing clients poll (E04).
public sealed class CreateDeviceIdentityHandler
    : ICommandHandler<CreateDeviceIdentityCommand, CreateDeviceIdentityResult>
{
    private readonly IDeviceIdentityLock _lock;
    private readonly IRepository<DeviceIdentity> _identities;
    private readonly IMachineIdentities _provider;
    private readonly IOptions<IdentityProviderOptions> _options;
    private readonly TimeProvider _time;
    private readonly ILogger<CreateDeviceIdentityHandler> _logger;

    public CreateDeviceIdentityHandler(
        IDeviceIdentityLock deviceLock,
        IRepository<DeviceIdentity> identities,
        IMachineIdentities provider,
        IOptions<IdentityProviderOptions> options,
        TimeProvider time,
        ILogger<CreateDeviceIdentityHandler> logger
    )
    {
        _lock = deviceLock;
        _identities = identities;
        _provider = provider;
        _options = options;
        _time = time;
        _logger = logger;
    }

    public async ValueTask<CreateDeviceIdentityResult> Handle(
        CreateDeviceIdentityCommand command,
        CancellationToken cancellationToken
    )
    {
        ArgumentNullException.ThrowIfNull(command);
        return DevicePublicKey.Parse(command.PublicKey) switch
        {
            DevicePublicKey publicKey => await CreateOrFind(command, publicKey, cancellationToken),
            ValidationError invalid => invalid,
            null => throw new UnreachableException(),
        };
    }

    private async Task<CreateDeviceIdentityResult> CreateOrFind(
        CreateDeviceIdentityCommand command,
        DevicePublicKey publicKey,
        CancellationToken cancellationToken
    )
    {
        await _lock.Acquire(command.DeviceId, cancellationToken);
        if (Now >= command.NotAfter)
            return new ConflictError();

        try
        {
            var existing = await _identities.GetById(command.DeviceId, cancellationToken);
            if (existing is not null)
                return await ReturnStored(existing, command, publicKey, cancellationToken);

            return await Create(command, publicKey, cancellationToken);
        }
        catch (MachineIdentityProviderException exception)
        {
            _logger.LogWarning(exception, "Identity provider call failed for device {DeviceId}.", command.DeviceId);
            return new IdentityProviderUnavailableError();
        }
    }

    private async Task<CreateDeviceIdentityResult> ReturnStored(
        DeviceIdentity identity,
        CreateDeviceIdentityCommand command,
        DevicePublicKey publicKey,
        CancellationToken cancellationToken
    )
    {
        if (!identity.IsActive || !identity.Matches(command.FamilyId, publicKey))
            return new ConflictError();

        var signIn = await _provider.GetSignIn(cancellationToken);
        return DeviceIdentityMapper.ToModel(identity, signIn.TokenEndpoint, signIn.AssertionAudience, signIn.Scopes);
    }

    private async Task<CreateDeviceIdentityResult> Create(
        CreateDeviceIdentityCommand command,
        DevicePublicKey publicKey,
        CancellationToken cancellationToken
    )
    {
        var user = await _provider.FindMachineUser(command.DeviceId, cancellationToken);
        if (user is { IsActive: false })
            return new ConflictError();

        var subject = await EnsureMachineUser(user, command, cancellationToken);
        var keyId = await _provider.ReplaceKey(subject, publicKey, cancellationToken);
        var signIn = await _provider.GetSignIn(cancellationToken);
        var account = new MachineAccount(_options.Value.Issuer, subject, keyId);
        var identity = DeviceIdentity.Create(command.DeviceId, command.FamilyId, publicKey, account, Now);
        _identities.Add(identity);
        _logger.LogInformation("Creating device identity {DeviceId}.", identity.Id);
        return DeviceIdentityMapper.ToModel(identity, signIn.TokenEndpoint, signIn.AssertionAudience, signIn.Scopes);
    }

    private DateTimeOffset Now => _time.GetUtcNow();

    private async Task<string> EnsureMachineUser(
        MachineUser? user,
        CreateDeviceIdentityCommand command,
        CancellationToken cancellationToken
    )
    {
        if (user is null)
            return await _provider.CreateMachineUser(command.DeviceId, command.FamilyId, cancellationToken);

        await _provider.SetFamily(user.Subject, command.FamilyId, cancellationToken);
        return user.Subject;
    }
}
