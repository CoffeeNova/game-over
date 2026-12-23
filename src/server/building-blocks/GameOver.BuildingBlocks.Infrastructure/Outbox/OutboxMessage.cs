using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.Infrastructure.Outbox;

// Not IFamilyOwned: the retry job reads the rows without a caller, and no request reads them (ADR-0031).
internal sealed class OutboxMessage : Entity
{
    private OutboxMessage(string eventName, Guid familyId, string payload, DateTimeOffset occurredAt)
    {
        EventName = eventName;
        FamilyId = familyId;
        Payload = payload;
        OccurredAt = occurredAt;
    }

    public string EventName { get; private set; }

    public Guid FamilyId { get; private set; }

    public string Payload { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : Set by EF Core and by ExecuteUpdate during delivery.
    public int FailedAttempts { get; private set; }

    public static OutboxMessage Create(string eventName, Guid familyId, string payload, DateTimeOffset occurredAt) =>
        new(eventName, familyId, payload, occurredAt);
}
