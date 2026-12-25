using GameOver.Web.Host.Configuration;
using GameOver.Web.Host.Provider;
using GameOver.Web.Host.Sessions;
using GameOver.Web.Host.SignIn;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Authentication.OpenIdConnect;
using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Protocols.OpenIdConnect;

namespace GameOver.Web.Host.Bootstrap;

internal static class SignInBootstrap
{
    private static readonly TimeSpan _sessionLifetime = TimeSpan.FromDays(14);
    private static readonly TimeSpan _providerTimeout = TimeSpan.FromSeconds(10);

    // offline_access is the standard scope that asks for a refresh token.
    private static readonly string[] _scopes = ["openid", "profile", "email", "offline_access"];

    private const string SessionCookieName = "__Host-Http-gameover";
    private const string ProviderHttpClient = "identity-provider";

    extension(IServiceCollection services)
    {
        // No default scheme on purpose (ADR-0016, Session).
        public void AddSignIn()
        {
            services.AddProviderClient();
            services.AddSessions();
            services.AddSchemes();
            services.AddSessionPolicy();
        }

        private void AddProviderClient()
        {
            services.AddHttpClient(ProviderHttpClient, client => client.Timeout = _providerTimeout);
            services.AddSingleton<IProviderDiscovery, ProviderDiscovery>();
        }

        private void AddSessions()
        {
            services.AddSingleton(TimeProvider.System);
            services.AddSingleton<IProviderTokenClient, ProviderTokenClient>();
            services.AddSingleton<ISessionTokenStore, SessionTokenStore>();
            services.AddScoped<SessionCookieEvents>();
        }

        private void AddSchemes()
        {
            services.AddScoped<SignInEvents>();
            services
                .AddAuthentication()
                .AddCookie(AuthenticationSchemes.Cookie, ConfigureCookie)
                .AddOpenIdConnect(AuthenticationSchemes.OpenIdConnect, ConfigureOpenIdConnect);
            services
                .AddOptions<CookieAuthenticationOptions>(AuthenticationSchemes.Cookie)
                .Configure<ISessionTokenStore>(
                    (options, sessions) => options.CookieManager = new SessionCookieManager(sessions)
                );
            services
                .AddOptions<OpenIdConnectOptions>(AuthenticationSchemes.OpenIdConnect)
                .Configure<IOptions<OidcOptions>, IHttpClientFactory>(ConfigureProvider);
        }

        private void AddSessionPolicy()
        {
            services
                .AddAuthorizationBuilder()
                .AddPolicy(SessionPolicy.Name, policy =>
                    policy.AddAuthenticationSchemes(AuthenticationSchemes.Cookie).RequireAuthenticatedUser()
                );
        }
    }

    private static void ConfigureCookie(CookieAuthenticationOptions options)
    {
        options.Cookie.Name = SessionCookieName;
        options.Cookie.Path = "/";
        options.Cookie.HttpOnly = true;
        options.Cookie.SecurePolicy = CookieSecurePolicy.Always;
        options.Cookie.SameSite = SameSiteMode.Strict;
        options.ExpireTimeSpan = _sessionLifetime;

        // Would put an old refresh token over a newer one (ADR-0016, Session).
        options.SlidingExpiration = false;
        options.EventsType = typeof(SessionCookieEvents);
    }

    private static void ConfigureOpenIdConnect(OpenIdConnectOptions options)
    {
        options.SignInScheme = AuthenticationSchemes.Cookie;
        options.ResponseType = OpenIdConnectResponseType.Code;
        options.ResponseMode = OpenIdConnectResponseMode.Query;
        options.UsePkce = true;
        options.SaveTokens = true;
        options.GetClaimsFromUserInfoEndpoint = true;
        options.MapInboundClaims = false;
        options.DisableTelemetry = true;
        options.EventsType = typeof(SignInEvents);

        // The handler would delete the session cookie for a plain GET from any site.
        options.RemoteSignOutPath = PathString.Empty;

        SendOnReturnFromProvider(options.CorrelationCookie);
        SendOnReturnFromProvider(options.NonceCookie);
    }

    // The provider returns with a cross-site navigation, which does not send Strict cookies.
    private static void SendOnReturnFromProvider(CookieBuilder cookie)
    {
        cookie.SameSite = SameSiteMode.Lax;
        cookie.SecurePolicy = CookieSecurePolicy.Always;
    }

    private static void ConfigureProvider(
        OpenIdConnectOptions options,
        IOptions<OidcOptions> oidc,
        IHttpClientFactory httpClients
    )
    {
        options.Authority = oidc.Value.Authority;
        options.ClientId = oidc.Value.ClientId;
        options.ClientSecret = oidc.Value.ClientSecret;
        options.RequireHttpsMetadata = !oidc.Value.AllowInsecureHttp;
        options.Backchannel = httpClients.CreateClient(ProviderHttpClient);
        options.Scope.Clear();
        foreach (var scope in _scopes.Append(oidc.Value.AudienceScope))
            options.Scope.Add(scope);
    }
}
