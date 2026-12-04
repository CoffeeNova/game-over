using System.Security.Cryptography;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.IdentityModel.Tokens;
using OpenIddictSpike.Server;
using static OpenIddict.Abstractions.OpenIddictConstants;

var builder = WebApplication.CreateBuilder(args);
var configuration = builder.Configuration;

var connectionString = configuration.GetConnectionString("Spike")
    ?? throw new InvalidOperationException("ConnectionStrings__Spike is not set.");
var webClientOrigin = new Uri(configuration["Spike:WebClientOrigin"] ?? "http://localhost:5210/");

builder.Services.AddDbContext<SpikeDbContext>(options =>
{
    options.UseNpgsql(connectionString);
    options.UseOpenIddict();
});

builder
    .Services.AddIdentity<IdentityUser, IdentityRole>(options =>
    {
        options.SignIn.RequireConfirmedEmail = true;
        // E02-F01-S01: length only, no composition rules.
        options.Password.RequiredLength = 10;
        options.Password.RequireDigit = false;
        options.Password.RequireLowercase = false;
        options.Password.RequireUppercase = false;
        options.Password.RequireNonAlphanumeric = false;
        options.Lockout.MaxFailedAccessAttempts = 5;
        options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(15);
    })
    .AddEntityFrameworkStores<SpikeDbContext>();

builder.Services.ConfigureApplicationCookie(options =>
{
    options.LoginPath = "/account/login";
    options.ReturnUrlParameter = "returnUrl";
    options.Cookie.HttpOnly = true;
    options.Cookie.SameSite = SameSiteMode.Lax;
});

builder
    .Services.AddOpenIddict()
    .AddCore(options => options.UseEntityFrameworkCore().UseDbContext<SpikeDbContext>())
    .AddServer(options =>
    {
        options
            .SetAuthorizationEndpointUris("connect/authorize")
            .SetTokenEndpointUris("connect/token")
            .SetDeviceAuthorizationEndpointUris("connect/device")
            .SetEndUserVerificationEndpointUris("connect/verify")
            .SetEndSessionEndpointUris("connect/endsession")
            .SetUserInfoEndpointUris("connect/userinfo");

        options
            .AllowAuthorizationCodeFlow()
            .RequireProofKeyForCodeExchange()
            .AllowDeviceAuthorizationFlow()
            .AllowRefreshTokenFlow();

        options.RegisterScopes(
            Scopes.OpenId,
            Scopes.Profile,
            Scopes.Email,
            Scopes.OfflineAccess,
            SpikeClients.ApiScope
        );

        // Defaults; the per-client settings written by the seeder override the refresh token lifetime.
        options.SetAccessTokenLifetime(SpikeClients.AccessTokenLifetime);
        options.SetRefreshTokenLifetime(SpikeClients.ParentRefreshTokenLifetime);

        // E02-F05-S03: 8 characters from an alphabet without look-alikes (no 0/O, 1/I/L, 2/Z, 5/S, 8/B), 10 minutes.
        options
            .SetUserCodeCharset([.. "34679ACDEFGHJKMNPQRTUVWXY".Select(static c => c.ToString())])
            .SetUserCodeLength(8)
            .SetUserCodeDisplayFormat("{0}{1}{2}{3}-{4}{5}{6}{7}")
            .SetUserCodeLifetime(TimeSpan.FromMinutes(10))
            .SetDeviceCodeLifetime(TimeSpan.FromMinutes(10));

        if (configuration["Spike:RefreshTokenReuseLeewaySeconds"] is { } leeway)
            options.SetRefreshTokenReuseLeeway(TimeSpan.FromSeconds(int.Parse(leeway, null)));

        AddKeys(options, configuration);

        options
            .UseAspNetCore()
            .EnableAuthorizationEndpointPassthrough()
            .EnableTokenEndpointPassthrough()
            .EnableEndUserVerificationEndpointPassthrough()
            .EnableEndSessionEndpointPassthrough()
            .EnableUserInfoEndpointPassthrough()
            // Spike only: plain HTTP on localhost. Production runs behind Caddy with TLS.
            .DisableTransportSecurityRequirement();
    })
    .AddValidation(options =>
    {
        options.UseLocalServer();
        options.UseAspNetCore();
    });

builder.Services.AddAuthorization();
builder.Services.AddAntiforgery();
builder.Services.AddCors(options =>
    options.AddDefaultPolicy(policy =>
        policy
            .WithOrigins(webClientOrigin.GetLeftPart(UriPartial.Authority))
            .WithHeaders("Authorization", "Content-Type")
            .WithMethods(HttpMethods.Get, HttpMethods.Post)
    )
);

var app = builder.Build();

app.UseCors();
app.UseAuthentication();
app.UseAuthorization();

app.MapGet("/", () => HtmlPages.Message("OpenIddict spike", "Authorization server for E02-F05-S01."));
app.MapAccountEndpoints();
app.MapConnectEndpoints();

// A short web panel access token lifetime lets a browser check see the panel renew its token.
var webAccessTokenLifetime = configuration["Spike:WebAccessTokenLifetimeSeconds"] is { } seconds
    ? TimeSpan.FromSeconds(int.Parse(seconds, null))
    : SpikeClients.AccessTokenLifetime;
await SpikeSeeder.Seed(app.Services, webClientOrigin, webAccessTokenLifetime, CancellationToken.None);
await app.RunAsync();

// Keys from configuration survive restarts and are shared between instances; without them, ephemeral keys are used
// and every restart invalidates all issued tokens.
static void AddKeys(OpenIddictServerBuilder options, IConfiguration configuration)
{
    var signingPem = configuration["Spike:SigningKeyPem"];
    var encryptionKey = configuration["Spike:EncryptionKey"];
    if (signingPem is null || encryptionKey is null)
    {
        options.AddEphemeralSigningKey().AddEphemeralEncryptionKey();
        return;
    }

    var rsa = RSA.Create();
    rsa.ImportFromPem(signingPem);
    options.AddSigningKey(new RsaSecurityKey(rsa));
    options.AddEncryptionKey(new SymmetricSecurityKey(Convert.FromBase64String(encryptionKey)));
}
