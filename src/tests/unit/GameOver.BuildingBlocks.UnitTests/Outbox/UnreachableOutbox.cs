using GameOver.BuildingBlocks.Application.Bootstrap;
using GameOver.BuildingBlocks.Application.Callers;
using GameOver.BuildingBlocks.Contracts;
using GameOver.BuildingBlocks.Domain;
using GameOver.BuildingBlocks.Infrastructure.Bootstrap;
using GameOver.BuildingBlocks.Infrastructure.Data;
using GameOver.BuildingBlocks.Infrastructure.Outbox;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace GameOver.BuildingBlocks.UnitTests.Outbox;

// Modules whose database cannot be reached: nothing tested with them may need a connection.
internal static class UnreachableOutbox
{
    public const string ModuleKey = "with-outbox";
    public const string NoOutboxKey = "without-outbox";
    public const string NoteAddedName = "test.note-added";

    public static ServiceProvider Services()
    {
        var services = new ServiceCollection();
        services.AddFakeLogging();
        services.AddSingleton(
            NpgsqlDataSource.Create(
                "Host=127.0.0.1;Port=1;Database=private-database;Username=private-user;Password=private-password"
            )
        );
        services.AddBuildingBlocksInfrastructure();
        services.AddModuleDbContext<NoteDbContext>(ModuleKey, ModuleKey);
        services.AddModuleDbContext<NoOutboxDbContext>(NoOutboxKey, NoOutboxKey);
        services.AddIntegrationEvent<NoteAddedDomainEvent, NoteAdded>(NoteAddedName, added => new NoteAdded(
            added.FamilyId
        ));
        services.AddIntegrationEvent<NoteRemovedDomainEvent, NoteRemoved>("test.note-removed", _ =>
            throw new InvalidOperationException("Mapping failure requested by the test.")
        );
        return services.BuildServiceProvider(validateScopes: true);
    }

    internal sealed class Note : AggregateRoot
    {
        public void Add() => RaiseDomainEvent(new NoteAddedDomainEvent(Guid.NewGuid()));

        public void Remove() => RaiseDomainEvent(new NoteRemovedDomainEvent(Guid.NewGuid()));
    }

    internal sealed record NoteAddedDomainEvent(Guid FamilyId) : IDomainEvent;

    internal sealed record NoteRemovedDomainEvent(Guid FamilyId) : IDomainEvent;

    internal sealed record NoteRenamedDomainEvent(Guid FamilyId) : IDomainEvent;

    internal sealed record NoteAdded(Guid FamilyId) : IIntegrationEvent;

    internal sealed record NoteRemoved(Guid FamilyId) : IIntegrationEvent;

    internal sealed class NoteDbContext : ModuleDbContext
    {
        public NoteDbContext(DbContextOptions<NoteDbContext> options, ICallerContext callerContext)
            : base(options, callerContext) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder)
        {
            modelBuilder.Entity<Note>();
            modelBuilder.AddOutbox();
        }
    }

    internal sealed class NoOutboxDbContext : ModuleDbContext
    {
        public NoOutboxDbContext(DbContextOptions<NoOutboxDbContext> options, ICallerContext callerContext)
            : base(options, callerContext) { }

        protected override void OnModelCreating(ModelBuilder modelBuilder) => modelBuilder.Entity<Note>();
    }
}
