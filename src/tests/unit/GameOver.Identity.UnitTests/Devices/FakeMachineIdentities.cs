using GameOver.Identity.Application.IdentityProvider;
using GameOver.Identity.Domain.Devices;

namespace GameOver.Identity.UnitTests.Devices;

// An in-memory identity provider that can fail once before a chosen step, to test retries after partial failures.
internal sealed class FakeMachineIdentities : IMachineIdentities
{
    public static readonly MachineSignIn SignIn = new(
        new Uri("https://issuer.test/oauth/v2/token"),
        "https://issuer.test",
        ["openid", "project-scope", "metadata-scope"]
    );

    private int _keyCounter;

    public Dictionary<string, FakeUser> Users { get; } = [];

    public FakeStep? FailBefore { get; set; }

    public int CreateCalls { get; private set; }

    public int Calls { get; private set; }

    public Task<MachineUser?> FindMachineUser(Guid deviceId, CancellationToken cancellationToken)
    {
        Step(FakeStep.Find);
        var user = Users.Values.SingleOrDefault(candidate => candidate.DeviceId == deviceId);
        return Task.FromResult(user is null ? null : new MachineUser(user.Subject, user.IsActive));
    }

    public Task<string> CreateMachineUser(Guid deviceId, Guid familyId, CancellationToken cancellationToken)
    {
        Step(FakeStep.Create);
        CreateCalls++;
        var user = new FakeUser($"subject-{Users.Count + 1}", deviceId) { FamilyId = familyId };
        Users.Add(user.Subject, user);
        return Task.FromResult(user.Subject);
    }

    public Task SetFamily(string subject, Guid familyId, CancellationToken cancellationToken)
    {
        Step(FakeStep.SetFamily);
        Users[subject].FamilyId = familyId;
        return Task.CompletedTask;
    }

    public Task<string> ReplaceKey(string subject, DevicePublicKey publicKey, CancellationToken cancellationToken)
    {
        Step(FakeStep.ReplaceKey);
        var keyId = $"key-{++_keyCounter}";
        Users[subject].Keys.Clear();
        Users[subject].Keys.Add(keyId, publicKey.Pem);
        return Task.FromResult(keyId);
    }

    public Task Deactivate(string subject, CancellationToken cancellationToken)
    {
        Step(FakeStep.Deactivate);
        if (Users.TryGetValue(subject, out var user))
            user.IsActive = false;
        return Task.CompletedTask;
    }

    public Task<MachineSignIn> GetSignIn(CancellationToken cancellationToken)
    {
        Step(FakeStep.SignIn);
        return Task.FromResult(SignIn);
    }

    private void Step(FakeStep step)
    {
        Calls++;
        if (FailBefore != step)
            return;

        FailBefore = null;
        throw new MachineIdentityProviderException($"Provider failed before {step}.");
    }
}

internal sealed class FakeUser
{
    public FakeUser(string subject, Guid deviceId)
    {
        Subject = subject;
        DeviceId = deviceId;
    }

    public string Subject { get; }

    public Guid DeviceId { get; }

    public Guid? FamilyId { get; set; }

    public bool IsActive { get; set; } = true;

    public Dictionary<string, string> Keys { get; } = [];
}

public enum FakeStep
{
    Find,
    Create,
    SetFamily,
    ReplaceKey,
    Deactivate,
    SignIn,
}
