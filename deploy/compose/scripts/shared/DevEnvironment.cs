// What zitadel-bootstrap.cs configures and dev-test.cs relies on.
internal static class DevEnvironment
{
    public const string ZitadelUrl = "http://localhost:8080";
    public const string ZitadelContainer = "gameover-dev-zitadel-1";
    public const string AdminTokenPath = "/zitadel/admin/admin.pat";
    public const string PanelHostUrl = "http://localhost:5090";
    public const string PanelRedirectUri = $"{PanelHostUrl}/signin-oidc";
    public const string ApiSecretsId = "gameover-host";
    public const string PanelSecretsId = "gameover-web-host";

    // Zitadel puts a project into the audience of an access token only when the client asks for this scope.
    public static string AudienceScope(string projectId) => $"urn:zitadel:iam:org:project:id:{projectId}:aud";
}

internal static class SecretKeys
{
    public const string ApiAuthority = "IdentityProvider:Authority";
    public const string ApiAudience = "IdentityProvider:Audience";
    public const string ApiParentClientId = "IdentityProvider:ParentClientId";
    public const string ApiServiceAccountKey = "IdentityProvider:Management:ServiceAccountKey";
    public const string PanelAuthority = "Oidc:Authority";
    public const string PanelAudience = "Oidc:Audience";
    public const string PanelAudienceScope = "Oidc:AudienceScope";
    public const string PanelClientId = "Oidc:ClientId";
    public const string PanelClientSecret = "Oidc:ClientSecret";
}

internal static class ZitadelSettingKeys
{
    public const string Masterkey = "ZITADEL_MASTERKEY";
    public const string AdminPassword = "ZITADEL_ADMIN_PASSWORD";
    public const string LoginCookieSecret = "ZITADEL_LOGIN_COOKIE_SECRET";
}
