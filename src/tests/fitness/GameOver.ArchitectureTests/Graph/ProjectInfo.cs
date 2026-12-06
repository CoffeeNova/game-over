namespace GameOver.ArchitectureTests.Graph;

// Directory: repository-relative, '/' separators. ProjectReferences: project names, not paths.
public sealed record ProjectInfo(
    string Name,
    string Directory,
    ProjectKind Kind,
    IReadOnlySet<string> TargetFrameworks,
    IReadOnlyList<string> ProjectReferences,
    IReadOnlyList<string> PackageReferences,
    IReadOnlyList<string> FrameworkReferences
);
