using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

public sealed class TestItem : AggregateRoot, IAuditable, IFamilyOwned
{
    private TestItem(string name, Guid familyId)
    {
        Name = name;
        FamilyId = familyId;
    }

    public string Name { get; private set; }

    public Guid FamilyId { get; private set; }

    public bool IsArchived { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : Set by AuditInterceptor through EF Core.
    public DateTimeOffset CreatedAt { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : Set by AuditInterceptor through EF Core.
    public DateTimeOffset UpdatedAt { get; private set; }

    public static TestItem Create(string name, Guid familyId)
    {
        var item = new TestItem(name, familyId);
        item.RaiseDomainEvent(new TestItemCreated(item.Id));
        return item;
    }

    public void Archive()
    {
        IsArchived = true;
        RaiseDomainEvent(new TestItemArchived(Id, FamilyId));
    }

    public void Restore()
    {
        IsArchived = false;
        RaiseDomainEvent(new TestItemRestored(Id, FamilyId));
    }

    public void Rename(string name)
    {
        Name = name;
        RaiseDomainEvent(new TestItemRenamed(Id));
    }
}

public sealed record TestItemCreated(Guid Id) : IDomainEvent;

public sealed record TestItemRenamed(Guid Id) : IDomainEvent;

public sealed record TestItemArchived(Guid Id, Guid FamilyId) : IDomainEvent;

public sealed record TestItemRestored(Guid Id, Guid FamilyId) : IDomainEvent;

public sealed record TestItemModel(Guid Id, string Name);
