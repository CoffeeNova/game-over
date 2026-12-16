namespace GameOver.IdentityProvider.E2ETests.Oidc;

internal sealed record AuthorizationRequest(Uri Url, string State, string CodeVerifier);
