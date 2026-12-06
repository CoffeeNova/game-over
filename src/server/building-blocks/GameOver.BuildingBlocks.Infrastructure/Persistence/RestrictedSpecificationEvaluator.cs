using Ardalis.Specification.EntityFrameworkCore;

namespace GameOver.BuildingBlocks.Infrastructure.Persistence;

/// <summary>
/// Ardalis evaluator without <see cref="IgnoreQueryFiltersEvaluator"/>, so specifications cannot bypass the family
/// query filter (ADR-0014).
/// </summary>
public sealed class RestrictedSpecificationEvaluator : SpecificationEvaluator
{
    private RestrictedSpecificationEvaluator()
    {
        Evaluators.RemoveAll(evaluator => evaluator is IgnoreQueryFiltersEvaluator);
    }

    public static RestrictedSpecificationEvaluator Instance { get; } = new();
}
