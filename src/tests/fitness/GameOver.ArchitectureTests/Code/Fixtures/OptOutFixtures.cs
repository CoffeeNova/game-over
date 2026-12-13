using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;

namespace GameOver.ArchitectureTests.OptOutFixtures
{
    public sealed class OptOutEntity : IFamilyOwned
    {
        public Guid FamilyId { get; init; }
    }
}

namespace GameOver.ArchitectureTests.OptOutFixtures.Families.Application
{
    public sealed class ApplicationOptOutCaller
    {
        public static IQueryable<OptOutEntity> Run(DbSet<OptOutEntity> set) => set.AcrossFamilies();
    }
}

namespace GameOver.ArchitectureTests.OptOutFixtures.Families.Api
{
    public sealed class ApiOptOutCaller
    {
        public static IQueryable<OptOutEntity> Run(DbSet<OptOutEntity> set) => set.AcrossFamilies();
    }
}

namespace GameOver.ArchitectureTests.OptOutFixtures.Host
{
    public sealed class HostOptOutCaller
    {
        public static IQueryable<OptOutEntity> Run(DbSet<OptOutEntity> set) => set.AcrossFamilies();
    }
}

// Host is not a module, so its Infrastructure namespace is not allowed to opt out.
namespace GameOver.ArchitectureTests.OptOutFixtures.Host.Infrastructure
{
    public sealed class HostInfrastructureOptOutCaller
    {
        public static IQueryable<OptOutEntity> Run(DbSet<OptOutEntity> set) => set.AcrossFamilies();
    }
}

namespace GameOver.ArchitectureTests.OptOutFixtures.Families.Infrastructure
{
    public sealed class InfrastructureOptOutCaller
    {
        public static IQueryable<OptOutEntity> Run(DbSet<OptOutEntity> set) => set.AcrossFamilies();
    }
}
