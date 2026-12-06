namespace GameOver.ArchitectureTests.Graph;

/// <summary>
/// Project kinds of a graph without module names (<c>Host</c>, <c>Module.Domain</c>, <c>Windows.Agent</c>), so a
/// real-graph test can prove its rule has something to check instead of passing on an empty graph (ADR-0014).
/// </summary>
public static class ProjectGraphShapes
{
    extension(ProjectGraph graph)
    {
        public IReadOnlySet<string> KindShapes =>
            graph.Projects.Values.Select(project => Shape(project.Kind)).ToHashSet();
    }

    private static string Shape(ProjectKind kind) =>
        kind switch
        {
            HostKind => "Host",
            BuildingBlockKind buildingBlock => $"BuildingBlock.{buildingBlock.Layer}",
            ModuleLayerKind module => $"Module.{module.Layer}",
            SharedKind shared => $"Shared.{shared.Name}",
            WebKind web => $"Web.{web.Name}",
            WindowsLayerKind windows => $"Windows.{windows.Layer}",
            UnknownKind => "Unknown",
        };
}
