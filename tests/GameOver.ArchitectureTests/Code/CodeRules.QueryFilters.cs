using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Extensions;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public static partial class CodeRules
{
    private const string IgnoreQueryFiltersMethod = "IgnoreQueryFilters(";

    /// <summary>
    /// No loaded type, in any namespace (including the global one), calls a method named IgnoreQueryFilters: the Ardalis
    /// specification builder extension and both EF Core overloads are matched by name. There is no exemption.
    /// </summary>
    public static IReadOnlyList<Violation> IgnoreQueryFiltersViolations(Architecture architecture)
    {
        var subjects = architecture.Types.ToList();
        if (subjects.Count == 0)
        {
            throw new InvalidOperationException("The architecture contains no types.");
        }

        return
        [
            .. subjects
                .SelectMany(type =>
                    type.Members.SelectMany(member => member.GetMethodCallDependencies())
                        .Where(call =>
                            call.TargetMember.Name.StartsWith(IgnoreQueryFiltersMethod, StringComparison.Ordinal)
                        )
                        .Select(call => new Violation(
                            type.FullName.Split('+')[0],
                            $"calls {call.TargetMember.FullName}."
                        ))
                )
                .Distinct(),
        ];
    }
}
