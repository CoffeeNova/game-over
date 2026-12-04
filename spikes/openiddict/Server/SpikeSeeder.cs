using System.Globalization;
using Microsoft.AspNetCore.Identity;
using OpenIddict.Abstractions;
using static OpenIddict.Abstractions.OpenIddictConstants;

namespace OpenIddictSpike.Server;

/// <summary>Creates the schema, the two public clients, and one verified parent. Idempotent.</summary>
public static class SpikeSeeder
{
    public static async Task Seed(
        IServiceProvider services,
        Uri webClientOrigin,
        TimeSpan webAccessTokenLifetime,
        CancellationToken cancellationToken
    )
    {
        await using var scope = services.CreateAsyncScope();
        var provider = scope.ServiceProvider;

        var db = provider.GetRequiredService<SpikeDbContext>();
        await db.Database.EnsureCreatedAsync(cancellationToken);

        var applications = provider.GetRequiredService<IOpenIddictApplicationManager>();
        if (await applications.FindByClientIdAsync(SpikeClients.WebPanel, cancellationToken) is null)
            await applications.CreateAsync(WebPanel(webClientOrigin, webAccessTokenLifetime), cancellationToken);
        if (await applications.FindByClientIdAsync(SpikeClients.WindowsDevice, cancellationToken) is null)
            await applications.CreateAsync(WindowsDevice(), cancellationToken);

        var scopes = provider.GetRequiredService<IOpenIddictScopeManager>();
        if (await scopes.FindByNameAsync(SpikeClients.ApiScope, cancellationToken) is null)
        {
            await scopes.CreateAsync(
                new OpenIddictScopeDescriptor { Name = SpikeClients.ApiScope, DisplayName = "Game Over API" },
                cancellationToken
            );
        }

        var users = provider.GetRequiredService<UserManager<IdentityUser>>();
        if (await users.FindByEmailAsync(SpikeClients.SeededParentEmail) is null)
        {
            var parent = new IdentityUser
            {
                UserName = SpikeClients.SeededParentEmail,
                Email = SpikeClients.SeededParentEmail,
                EmailConfirmed = true,
            };
            var created = await users.CreateAsync(parent, SpikeClients.SeededParentPassword);
            if (!created.Succeeded)
            {
                throw new InvalidOperationException(
                    "Seeding the parent failed: " + string.Join(", ", created.Errors.Select(static e => e.Code))
                );
            }
        }
    }

    private static OpenIddictApplicationDescriptor WebPanel(Uri origin, TimeSpan accessTokenLifetime)
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = SpikeClients.WebPanel,
            ClientType = ClientTypes.Public,
            ConsentType = ConsentTypes.Implicit,
            DisplayName = "Game Over web panel",
            RedirectUris = { new Uri(origin, "authentication/login-callback") },
            PostLogoutRedirectUris = { new Uri(origin, "authentication/logout-callback") },
            Permissions =
            {
                Permissions.Endpoints.Authorization,
                Permissions.Endpoints.Token,
                Permissions.Endpoints.EndSession,
                Permissions.GrantTypes.AuthorizationCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.ResponseTypes.Code,
                Permissions.Scopes.Profile,
                Permissions.Scopes.Email,
                Permissions.Prefixes.Scope + SpikeClients.ApiScope,
            },
            Requirements = { Requirements.Features.ProofKeyForCodeExchange },
        };
        SetLifetimes(descriptor, accessTokenLifetime, SpikeClients.ParentRefreshTokenLifetime);
        return descriptor;
    }

    private static OpenIddictApplicationDescriptor WindowsDevice()
    {
        var descriptor = new OpenIddictApplicationDescriptor
        {
            ClientId = SpikeClients.WindowsDevice,
            ClientType = ClientTypes.Public,
            DisplayName = "Game Over Windows service",
            Permissions =
            {
                Permissions.Endpoints.DeviceAuthorization,
                Permissions.Endpoints.Token,
                Permissions.GrantTypes.DeviceCode,
                Permissions.GrantTypes.RefreshToken,
                Permissions.Prefixes.Scope + SpikeClients.ApiScope,
            },
        };
        SetLifetimes(descriptor, SpikeClients.AccessTokenLifetime, SpikeClients.DeviceRefreshTokenLifetime);
        return descriptor;
    }

    /// <summary>Per-client lifetimes: parents and devices need different refresh token lifetimes (E02-F05-S04).</summary>
    private static void SetLifetimes(
        OpenIddictApplicationDescriptor descriptor,
        TimeSpan accessTokenLifetime,
        TimeSpan refreshTokenLifetime
    )
    {
        descriptor.Settings[Settings.TokenLifetimes.AccessToken] = accessTokenLifetime.ToString(
            "c",
            CultureInfo.InvariantCulture
        );
        descriptor.Settings[Settings.TokenLifetimes.RefreshToken] = refreshTokenLifetime.ToString(
            "c",
            CultureInfo.InvariantCulture
        );
    }
}
