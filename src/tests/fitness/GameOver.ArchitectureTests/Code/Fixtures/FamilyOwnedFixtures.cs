using GameOver.BuildingBlocks.Domain;

namespace GameOver.FamilyOwnedFixtures.Domain
{
    public sealed class UnmarkedEntity
    {
        public required Guid FamilyId { get; init; }
    }

    public sealed class UnmarkedHolder
    {
        public sealed class UnmarkedNested
        {
            public required Guid FamilyId { get; init; }
        }
    }

    public sealed class MarkedEntity : IFamilyOwned
    {
        public required Guid FamilyId { get; init; }
    }

    // Implements IFamilyRoot outside Families.Domain.
    public sealed class MisplacedFamilyRoot : IFamilyRoot
    {
        public required Guid FamilyId { get; init; }
    }

    public sealed class StringFamilyId
    {
        public required string FamilyId { get; init; }
    }

    public sealed class OtherGuidProperty
    {
        public required Guid OtherFamilyId { get; init; }
    }

    // A domain event is not persisted, so the family query filter never applies to it.
    public sealed record FamilyEvent(Guid FamilyId) : IDomainEvent;

    // Derives from Entity, so it may be mapped and is still checked.
    public sealed class EntityEvent : Entity, IDomainEvent
    {
        public required Guid FamilyId { get; init; }
    }
}

namespace GameOver.FamilyOwnedFixtures.Families.Domain
{
    public sealed class AllowedFamilyRoot : IFamilyRoot
    {
        public required Guid FamilyId { get; init; }
    }
}

// Host is not a module, so its Domain namespace is not checked.
namespace GameOver.Host.Domain
{
    public sealed class HostEntityWithoutMarker
    {
        public required Guid FamilyId { get; init; }
    }
}

namespace GameOver.FamilyOwnedFixtures.Application
{
    public sealed class UnmarkedOutsideDomain
    {
        public required Guid FamilyId { get; init; }
    }
}
