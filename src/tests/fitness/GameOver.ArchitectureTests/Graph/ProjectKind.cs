namespace GameOver.ArchitectureTests.Graph;

/// <summary>What a production project is, derived from its path below the source root and its name.</summary>
public closed record ProjectKind;

public sealed record HostKind : ProjectKind;

public sealed record BuildingBlockKind(string Layer) : ProjectKind;

public sealed record ModuleLayerKind(string Module, string Layer) : ProjectKind;

public sealed record SharedKind(string Name) : ProjectKind;

public sealed record WebKind(string Name) : ProjectKind;

public sealed record WindowsLayerKind(string Layer) : ProjectKind;

public sealed record UnknownKind(string Reason) : ProjectKind;
