using GameOver.Server.E2ETests.Oidc;

namespace GameOver.Server.E2ETests.Provider;

internal sealed class SecondOidcApp : IAsyncDisposable
{
    private readonly ZitadelAdmin _admin;
    private readonly string _projectId;
    private readonly string _appId;

    public SecondOidcApp(ZitadelAdmin admin, string projectId, string appId, OidcClientCredentials credentials)
    {
        _admin = admin;
        _projectId = projectId;
        _appId = appId;
        Credentials = credentials;
    }

    public OidcClientCredentials Credentials { get; }

    // Not the test's token: a cancelled test must not leave its client at the provider.
    public async ValueTask DisposeAsync() => await _admin.DeleteClient(_projectId, _appId, CancellationToken.None);
}
