namespace GameOver.ArchitectureTests.Graph;

public static class PackageRules
{
    private static readonly string[] _aspNetCorePackages = ["Microsoft.AspNetCore"];
    private static readonly string[] _dataAccessPackages = ["Microsoft.EntityFrameworkCore", "Npgsql"];
    private static readonly string[] _resiliencePackages = [ResiliencePackage];
    internal const string ResiliencePackage = "Microsoft.Extensions.Http.Resilience";
    private const string AspNetCoreFramework = "Microsoft.AspNetCore.App";

    public static IReadOnlyList<Violation> ForbiddenPackages(ProjectGraph graph)
    {
        List<Violation> violations = [];
        foreach (var project in graph.Projects.Values)
        {
            switch (project.Kind)
            {
                case BuildingBlockKind { Layer: "Domain" }:
                    violations.AddRange(AnyDependency(project, "building block Domain has no dependencies"));
                    break;
                case ModuleLayerKind { Layer: "Contracts" }:
                    violations.AddRange(
                        AnyDependency(
                            project,
                            "a module Contracts project references only GameOver.BuildingBlocks.Contracts and GameOver.Shared.Contracts"
                        )
                    );
                    break;
                case ModuleLayerKind { Layer: "Domain" }:
                    violations.AddRange(
                        Check(
                            project,
                            [.. _dataAccessPackages, .. _aspNetCorePackages, "Ardalis.Specification", "Mediator"]
                        )
                    );
                    break;
                case ModuleLayerKind { Layer: "Application" }:
                    violations.AddRange(Check(project, [.. _dataAccessPackages, .. _aspNetCorePackages]));
                    break;
                case WindowsLayerKind { Layer: not "Infrastructure" }:
                    violations.AddRange(CheckPackages(project, _resiliencePackages));
                    break;
            }
        }

        return violations;
    }

    private static IEnumerable<Violation> AnyDependency(ProjectInfo project, string reason) =>
        [
            .. project.PackageReferences.Select(package => new Violation(
                project.Name,
                $"references package {package}; {reason}."
            )),
            .. project.FrameworkReferences.Select(framework => new Violation(
                project.Name,
                $"references framework {framework}; {reason}."
            )),
        ];

    private static IEnumerable<Violation> Check(ProjectInfo project, string[] forbiddenPrefixes)
    {
        foreach (var violation in CheckPackages(project, forbiddenPrefixes))
            yield return violation;

        if (project.FrameworkReferences.Contains(AspNetCoreFramework))
            yield return new Violation(project.Name, $"references framework {AspNetCoreFramework}.");
    }

    private static IEnumerable<Violation> CheckPackages(ProjectInfo project, string[] forbiddenPrefixes)
    {
        foreach (var package in project.PackageReferences)
        {
            var prefix = forbiddenPrefixes.FirstOrDefault(prefix =>
                package.StartsWith(prefix, StringComparison.Ordinal)
            );
            if (prefix is not null)
            {
                yield return new Violation(
                    project.Name,
                    $"references package {package}, which matches forbidden prefix {prefix}."
                );
            }
        }
    }
}
