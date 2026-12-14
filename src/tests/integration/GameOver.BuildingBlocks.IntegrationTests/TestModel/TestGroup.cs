using GameOver.BuildingBlocks.Domain;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel;

public sealed class TestGroup : AggregateRoot, IFamilyRoot
{
    private TestGroup()
    {
        FamilyId = Id;
    }

    public Guid FamilyId { get; private set; }

    public static TestGroup Create() => new();
}
