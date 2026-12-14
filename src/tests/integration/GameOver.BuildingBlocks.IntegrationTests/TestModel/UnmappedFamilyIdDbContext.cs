using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Data;
using Microsoft.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

// A family-owned root that does not map FamilyId: neither the query filter nor the write checks could rely on it.
public sealed class UnmappedFamilyIdDbContext : ModuleDbContext
{
    public const string Schema = "unmapped_test";

    public UnmappedFamilyIdDbContext(DbContextOptions<UnmappedFamilyIdDbContext> options, ICallerContext callerContext)
        : base(options, callerContext) { }

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(Schema);
        modelBuilder.Entity<UnmappedFamilyIdRoot>(root =>
        {
            root.HasKey(e => e.Id);
            root.Ignore(e => e.FamilyId);
        });
    }
}

public sealed class UnmappedFamilyIdRoot : IFamilyOwned
{
    public Guid Id { get; init; }

    public Guid FamilyId { get; init; }
}
