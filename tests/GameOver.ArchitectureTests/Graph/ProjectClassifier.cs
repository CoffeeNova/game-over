namespace GameOver.ArchitectureTests.Graph;

public static class ProjectClassifier
{
    public static readonly IReadOnlyList<string> ServerLayers =
    [
        "Domain",
        "Application",
        "Infrastructure",
        "Api",
        "Contracts",
    ];

    public static readonly IReadOnlyList<string> WindowsLayers =
    [
        "Domain",
        "Application",
        "Infrastructure",
        "Contracts",
        "Service",
        "Agent",
    ];

    private const string Prefix = "GameOver.";

    // relativeDirectory: project directory relative to the repository root, with '/' separators.
    public static ProjectKind Classify(string relativeDirectory, string projectName)
    {
        string[] segments = relativeDirectory.Split('/');
        if (segments is not ["src", .. var rest] || rest.Length == 0 || rest[^1] != projectName)
            return new UnknownKind($"Directory '{relativeDirectory}' does not end with the project name.");

        return rest switch
        {
            ["Server", "Host", _] when projectName == "GameOver.Host" => new HostKind(),
            ["Server", "BuildingBlocks", _] => ClassifyLayer(projectName, $"{Prefix}BuildingBlocks.", ServerLayers)
                is { } layer
                ? new BuildingBlockKind(layer)
                : Unknown(relativeDirectory),
            ["Server", "Modules", var module, _] => ClassifyLayer(projectName, $"{Prefix}{module}.", ServerLayers)
                is { } layer
                ? new ModuleLayerKind(module, layer)
                : Unknown(relativeDirectory),
            ["Shared", var name, _] when projectName == $"{Prefix}Shared.{name}" => new SharedKind(name),
            ["Web", var name, _] when projectName == $"{Prefix}Web.{name}" => new WebKind(name),
            ["Windows", _] => ClassifyLayer(projectName, $"{Prefix}Windows.", WindowsLayers) is { } layer
                ? new WindowsLayerKind(layer)
                : Unknown(relativeDirectory),
            _ => Unknown(relativeDirectory),
        };
    }

    private static string? ClassifyLayer(string projectName, string namePrefix, IReadOnlyList<string> layers)
    {
        if (!projectName.StartsWith(namePrefix, StringComparison.Ordinal))
            return null;

        var layer = projectName[namePrefix.Length..];
        return layers.Contains(layer) ? layer : null;
    }

    private static UnknownKind Unknown(string relativeDirectory) =>
        new($"Directory '{relativeDirectory}' and its project name fit no known project kind.");
}
