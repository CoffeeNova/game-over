using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;

namespace OpenIddictSpike.Server;

/// <summary>
/// One context for ASP.NET Core Identity and the OpenIddict entities, both in the <c>identity</c> schema, as the
/// Identity module would own them.
/// </summary>
public sealed class SpikeDbContext : IdentityDbContext<IdentityUser>
{
    public const string Schema = "identity";

    public SpikeDbContext(DbContextOptions<SpikeDbContext> options)
        : base(options) { }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        builder.HasDefaultSchema(Schema);
        base.OnModelCreating(builder);
    }
}
