namespace GameOver.ArchitectureTests.Graph;

/// <summary>What a project under <c>src/</c> is, derived from its path and name.</summary>
public closed record class ProjectKind;

public sealed record HostKind : ProjectKind;

public sealed record BuildingBlockKind(string Layer) : ProjectKind;

public sealed record ModuleLayerKind(string Module, string Layer) : ProjectKind;

public sealed record SharedKind(string Name) : ProjectKind;

public sealed record WebKind(string Name) : ProjectKind;

public sealed record WindowsLayerKind(string Layer) : ProjectKind;

public sealed record UnknownKind(string Reason) : ProjectKind;
