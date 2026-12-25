namespace GameOver.ArchitectureTests.Graph;

public static class ReferenceRules
{
    // A module layer may reference the building block of its own layer and the ones that block references.
    private static readonly Dictionary<string, string[]> _buildingBlockLayersOfModuleLayer = new()
    {
        ["Domain"] = ["Domain", "Contracts"],
        ["Contracts"] = ["Contracts"],
        ["Application"] = ["Application", "Domain", "Contracts"],
        ["Infrastructure"] = ["Infrastructure", "Application", "Domain", "Contracts"],
        ["Api"] = ["Api", "Application", "Domain", "Contracts"],
    };

    public static IReadOnlyList<Violation> DisallowedReferences(ProjectGraph graph)
    {
        List<Violation> violations = [];
        foreach (var project in graph.Projects.Values)
        {
            foreach (var reference in project.ProjectReferences)
            {
                if (!graph.Projects.TryGetValue(reference, out var target))
                {
                    violations.Add(
                        new Violation(project.Name, $"references {reference}, which is not a project under src/.")
                    );
                }
                else if (!IsAllowed(project, target))
                {
                    violations.Add(
                        new Violation(
                            project.Name,
                            $"references {reference}, which a {Describe(project.Kind)} must not reference."
                        )
                    );
                }
            }
        }

        return violations;
    }

    public static IReadOnlyList<Violation> SharedReachingOutward(ProjectGraph graph)
    {
        List<Violation> violations = [];
        foreach (var project in graph.Projects.Values.Where(project => project.Kind is SharedKind))
        {
            var outward = graph
                .ReferenceClosure(project.Name)
                .Where(name => graph.Projects.TryGetValue(name, out var target) && target.Kind is not SharedKind)
                .Order()
                .ToList();
            if (outward.Count > 0)
            {
                violations.Add(
                    new Violation(project.Name, $"reaches non-Shared projects: {string.Join(", ", outward)}.")
                );
            }
        }

        return violations;
    }

    public static IReadOnlyList<Violation> PlatformLayersReachingWindowsTargets(ProjectGraph graph)
    {
        List<Violation> violations = [];
        var portableLayers = graph.Projects.Values.Where(project =>
            project.Kind is WindowsLayerKind { Layer: "Domain" or "Application" }
        );
        foreach (var project in portableLayers)
        {
            var windowsTargets = graph
                .ReferenceClosure(project.Name)
                .Prepend(project.Name)
                .Where(name => graph.Projects.TryGetValue(name, out var target) && TargetsWindows(target))
                .Order()
                .ToList();
            if (windowsTargets.Count > 0)
            {
                violations.Add(
                    new Violation(
                        project.Name,
                        $"reaches net11.0-windows projects: {string.Join(", ", windowsTargets)}."
                    )
                );
            }
        }

        return violations;
    }

    public static IReadOnlyList<Violation> WebReachingForbiddenProjects(ProjectGraph graph)
    {
        List<Violation> violations = [];
        foreach (var project in graph.Projects.Values.Where(project => project.Kind is WebKind))
        {
            var forbidden = graph
                .ReferenceClosure(project.Name)
                .Where(name => graph.Projects.TryGetValue(name, out var target) && IsForbiddenForWeb(target.Kind))
                .Order()
                .ToList();
            if (forbidden.Count > 0)
            {
                violations.Add(
                    new Violation(
                        project.Name,
                        $"reaches projects a web project must not depend on: {string.Join(", ", forbidden)}."
                    )
                );
            }
        }

        return violations;
    }

    private static bool IsForbiddenForWeb(ProjectKind kind) =>
        kind is HostKind or BuildingBlockKind or ModuleLayerKind or SharedKind { Name: "Policy" };

    private static bool TargetsWindows(ProjectInfo project) =>
        project.TargetFrameworks.Any(framework => framework.Contains("-windows", StringComparison.OrdinalIgnoreCase));

    private static bool IsAllowed(ProjectInfo from, ProjectInfo to) =>
        from.Kind switch
        {
            HostKind => to.Kind is BuildingBlockKind or ModuleLayerKind or SharedKind,
            BuildingBlockKind buildingBlock => BuildingBlockMayReference(buildingBlock.Layer, to),
            ModuleLayerKind module => ModuleLayerMayReference(module, to),
            SharedKind { Name: "Policy" } => false,
            SharedKind => to.Kind is SharedKind,
            WindowsLayerKind windows => WindowsLayerMayReference(windows.Layer, to),
            WebKind web => WebMayReference(web.Name, to),
            UnknownKind => true,
        };

    private static bool BuildingBlockMayReference(string layer, ProjectInfo to) =>
        layer switch
        {
            "Domain" => to.Kind is BuildingBlockKind { Layer: "Contracts" },
            "Application" => to.Kind is BuildingBlockKind { Layer: "Domain" or "Contracts" },
            "Infrastructure" => to.Kind is BuildingBlockKind { Layer: "Application" },
            "Api" => to.Kind is BuildingBlockKind { Layer: "Application" } or SharedKind { Name: "Contracts" },
            _ => false,
        };

    private static bool ModuleLayerMayReference(ModuleLayerKind module, ProjectInfo to)
    {
        var ownLayer = to.Kind is ModuleLayerKind other && other.Module == module.Module ? other.Layer : null;
        var buildingBlockLayer = to.Kind is BuildingBlockKind buildingBlock ? buildingBlock.Layer : null;
        var buildingBlockAllowed =
            buildingBlockLayer is not null
            && _buildingBlockLayersOfModuleLayer[module.Layer].Contains(buildingBlockLayer);

        return module.Layer switch
        {
            "Domain" => buildingBlockAllowed || to.Kind is SharedKind { Name: "Policy" },
            "Contracts" => buildingBlockAllowed || to.Kind is SharedKind { Name: "Contracts" },
            "Application" => buildingBlockAllowed
                || ownLayer is "Domain" or "Contracts"
                || to.Kind is ModuleLayerKind { Layer: "Contracts" } or SharedKind { Name: "Contracts" or "Policy" },
            "Infrastructure" => buildingBlockAllowed || ownLayer is "Application" or "Domain",
            "Api" => buildingBlockAllowed
                || ownLayer is "Application" or "Infrastructure"
                || to.Kind is SharedKind { Name: "Contracts" },
            _ => false,
        };
    }

    private static bool WindowsLayerMayReference(string layer, ProjectInfo to) =>
        layer switch
        {
            "Application" => to.Kind
                is WindowsLayerKind { Layer: "Domain" or "Contracts" }
                    or SharedKind { Name: "Policy" or "Contracts" },
            "Infrastructure" => to.Kind is WindowsLayerKind { Layer: "Application" or "Domain" },
            "Service" => to.Kind is WindowsLayerKind { Layer: "Application" or "Infrastructure" },
            "Agent" => to.Kind is WindowsLayerKind { Layer: "Contracts" } or SharedKind { Name: "Theming" },
            _ => false,
        };

    private static bool WebMayReference(string name, ProjectInfo to) =>
        name switch
        {
            "Panel" => to.Kind is SharedKind { Name: "Contracts" or "Theming" },
            "Host" => to.Kind is WebKind { Name: "Panel" } or SharedKind { Name: "Contracts" },
            _ => false,
        };

    private static string Describe(ProjectKind kind) =>
        kind switch
        {
            HostKind => "host project",
            BuildingBlockKind buildingBlock => $"building block {buildingBlock.Layer} project",
            ModuleLayerKind module => $"{module.Module} {module.Layer} project",
            SharedKind shared => $"Shared.{shared.Name} project",
            WebKind web => $"Web.{web.Name} project",
            WindowsLayerKind windows => $"Windows {windows.Layer} project",
            UnknownKind => "project",
        };
}
