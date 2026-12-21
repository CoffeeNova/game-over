using System.Collections.Concurrent;
using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Host.IntegrationTests.Identity.Devices;

// Thread-safe in-memory provider. Creating waits a little, so two unserialized creates would both see no user.
internal sealed class FakeMachineIdentityProvider : IMachineIdentities
{
    public static readonly MachineSignIn SignIn = new(
        new Uri("https://issuer.test/oauth/v2/token"),
        "https://issuer.test",
        ["openid", "project", "metadata"]
    );

    private int _createCalls;
    private int _keyCounter;

    public ConcurrentDictionary<Guid, FakeMachineUser> Users { get; } = new();

    public bool FailNextReplaceKey { get; set; }

    // While above zero, each CreateMachineUser fails and decrements it.
    public int FailNextCreates { get; set; }

    // While above zero, each Deactivate fails and decrements it.
    public int FailNextDeactivates { get; set; }

    // Awaited at the start of CreateMachineUser with the device ID, so a test can change state during the provider call.
    public Func<Guid, Task>? BeforeCreate { get; set; }

    public int CreateCalls => _createCalls;

    public static string Subject(Guid deviceId) => $"machine-{deviceId:N}";

    public Task<MachineUser?> FindMachineUser(Guid deviceId, CancellationToken cancellationToken) =>
        Task.FromResult(
            Users.TryGetValue(deviceId, out var user) ? new MachineUser(user.Subject, user.IsActive) : null
        );

    public async Task<string> CreateMachineUser(Guid deviceId, Guid familyId, CancellationToken cancellationToken)
    {
        if (BeforeCreate is { } before)
            await before(deviceId);

        if (FailNextCreates > 0)
        {
            FailNextCreates--;
            throw new MachineIdentityProviderException("Provider failed.");
        }

        Interlocked.Increment(ref _createCalls);
        await Task.Delay(TimeSpan.FromMilliseconds(200), cancellationToken);
        var user = new FakeMachineUser(Subject(deviceId)) { FamilyId = familyId };
        Users[deviceId] = user;
        return user.Subject;
    }

    public Task SetFamily(string subject, Guid familyId, CancellationToken cancellationToken)
    {
        BySubject(subject).FamilyId = familyId;
        return Task.CompletedTask;
    }

    public Task<string> ReplaceKey(string subject, DevicePublicKey publicKey, CancellationToken cancellationToken)
    {
        if (FailNextReplaceKey)
        {
            FailNextReplaceKey = false;
            throw new MachineIdentityProviderException("Provider failed.");
        }

        var user = BySubject(subject);
        user.KeyId = $"key-{Interlocked.Increment(ref _keyCounter)}";
        user.PublicKey = publicKey.Pem;
        return Task.FromResult(user.KeyId);
    }

    public Task Deactivate(string subject, CancellationToken cancellationToken)
    {
        if (FailNextDeactivates > 0)
        {
            FailNextDeactivates--;
            throw new MachineIdentityProviderException("Provider failed.");
        }

        BySubject(subject).IsActive = false;
        return Task.CompletedTask;
    }

    public Task<MachineSignIn> GetSignIn(CancellationToken cancellationToken) => Task.FromResult(SignIn);

    private FakeMachineUser BySubject(string subject) => Users.Values.Single(user => user.Subject == subject);
}

internal sealed class FakeMachineUser
{
    public FakeMachineUser(string subject) => Subject = subject;

    public string Subject { get; }

    public Guid FamilyId { get; set; }

    public string? KeyId { get; set; }

    public string? PublicKey { get; set; }

    public bool IsActive { get; set; } = true;
}
