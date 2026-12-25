using Ardalis.Specification.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Data;

// Without IgnoreQueryFiltersEvaluator, specifications cannot bypass the family query filter (ADR-0014).
internal sealed class RestrictedSpecificationEvaluator : SpecificationEvaluator
{
    private RestrictedSpecificationEvaluator()
    {
        Evaluators.RemoveAll(evaluator => evaluator is IgnoreQueryFiltersEvaluator);
    }

    public static RestrictedSpecificationEvaluator Instance { get; } = new();
}
