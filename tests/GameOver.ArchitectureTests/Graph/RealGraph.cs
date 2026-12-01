namespace GameOver.ArchitectureTests.Graph;

public static class RealGraph
{
    private static readonly Lazy<ProjectGraph> _instance = new(() =>
        ProjectGraph.Load(ProjectGraph.FindRepositoryRoot())
    );

    public static ProjectGraph Value => _instance.Value;
}
