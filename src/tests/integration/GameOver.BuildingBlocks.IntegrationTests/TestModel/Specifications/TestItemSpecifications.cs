using Ardalis.Specification;

namespace GameOver.BuildingBlocks.IntegrationTests.TestModel.Specifications;

public sealed class TestItemsByNamePrefixSpec : Specification<TestItem>
{
    public TestItemsByNamePrefixSpec(string prefix)
    {
        Query.Where(e => e.Name.StartsWith(prefix));
    }
}

public sealed class AllTestItemsSpec : Specification<TestItem>;

public sealed class AllTestItemsIgnoringFiltersSpec : Specification<TestItem>
{
    public AllTestItemsIgnoringFiltersSpec()
    {
        Query.IgnoreQueryFilters();
    }
}

public sealed class TestItemModelsSpec : Specification<TestItem, TestItemModel>
{
    public TestItemModelsSpec()
    {
        Query.OrderBy(e => e.Name);
        Query.Select(e => new TestItemModel(e.Id, e.Name));
    }
}
