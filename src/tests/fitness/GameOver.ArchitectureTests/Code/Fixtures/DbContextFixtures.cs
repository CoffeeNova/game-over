using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace GameOver.ArchitectureTests.DbContextFixtures.Contexts
{
    public sealed class PlainDbContext : DbContext;

    public class MiddleDbContext : DbContext;

    public sealed class DerivedFromMiddleDbContext : MiddleDbContext;

    public sealed class ScopedDbContext : ModuleDbContext
    {
        public ScopedDbContext(DbContextOptions<ScopedDbContext> options, ICallerContext callerContext)
            : base(options, callerContext) { }
    }
}

namespace GameOver.ArchitectureTests.DbContextFixtures.Registrations
{
    public sealed class AddDbContextCaller
    {
        public static void Run(IServiceCollection services) => services.AddDbContext<Contexts.PlainDbContext>();
    }

    public sealed class AddDbContextPoolCaller
    {
        public static void Run(IServiceCollection services) =>
            services.AddDbContextPool<Contexts.PlainDbContext>(_ => { });
    }

    public sealed class AddDbContextFactoryCaller
    {
        public static void Run(IServiceCollection services) =>
            services.AddDbContextFactory<Contexts.PlainDbContext>(_ => { });
    }

    public sealed class CleanRegistrationCaller
    {
        public static void Run(IServiceCollection services) => services.AddScoped<Contexts.ScopedDbContext>();
    }
}

namespace GameOver.ArchitectureTests.DbContextFixtures.BuildingBlocks.Infrastructure
{
    public sealed class AllowedRegistrationCaller
    {
        public static void Run(IServiceCollection services) => services.AddDbContext<Contexts.ScopedDbContext>();
    }
}
