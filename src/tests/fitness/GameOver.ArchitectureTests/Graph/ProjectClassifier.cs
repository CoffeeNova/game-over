using System.Text;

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

    // relativeDirectory: project directory relative to the source root (the folder with GameOver.slnx), with '/'
    // separators. Folders above a project are kebab-case of the name part they stand for (ADR-0021).
    public static ProjectKind Classify(string relativeDirectory, string projectName)
    {
        string[] segments = relativeDirectory.Split('/');
        if (segments.Length < 2 || segments[^1] != projectName)
            return new UnknownKind($"Directory '{relativeDirectory}' does not end with the project name.");

        return segments switch
        {
            ["server", "host", _] when projectName == "GameOver.Host" => new HostKind(),
            ["server", "building-blocks", _] => ClassifyLayer(projectName, $"{Prefix}BuildingBlocks.", ServerLayers)
                is { } layer
                ? new BuildingBlockKind(layer)
                : Unknown(relativeDirectory),
            ["server", "modules", var folder, _] => ClassifyModuleLayer(projectName, folder) is { } kind
                ? kind
                : Unknown(relativeDirectory),
            ["shared", var folder, _] when NameAfter($"{Prefix}Shared.", projectName, folder) is { } name =>
                new SharedKind(name),
            ["web", var folder, _] when NameAfter($"{Prefix}Web.", projectName, folder) is { } name => new WebKind(
                name
            ),
            ["windows", _] => ClassifyLayer(projectName, $"{Prefix}Windows.", WindowsLayers) is { } layer
                ? new WindowsLayerKind(layer)
                : Unknown(relativeDirectory),
            _ => Unknown(relativeDirectory),
        };
    }

    private static ModuleLayerKind? ClassifyModuleLayer(string projectName, string folder)
    {
        if (!projectName.StartsWith(Prefix, StringComparison.Ordinal))
            return null;

        string[] parts = projectName[Prefix.Length..].Split('.');
        if (parts is not [var module, var layer] || !ServerLayers.Contains(layer) || !IsFolderOf(module, folder))
            return null;

        return new ModuleLayerKind(module, layer);
    }

    // The single name part after namePrefix, when its kebab-case form is the folder.
    private static string? NameAfter(string namePrefix, string projectName, string folder)
    {
        if (!projectName.StartsWith(namePrefix, StringComparison.Ordinal))
            return null;

        var name = projectName[namePrefix.Length..];
        return !name.Contains('.', StringComparison.Ordinal) && IsFolderOf(name, folder) ? name : null;
    }

    private static string? ClassifyLayer(string projectName, string namePrefix, IReadOnlyList<string> layers)
    {
        if (!projectName.StartsWith(namePrefix, StringComparison.Ordinal))
            return null;

        var layer = projectName[namePrefix.Length..];
        return layers.Contains(layer) ? layer : null;
    }

    // Name parts are PascalCase; the folder for one is its kebab-case form.
    private static bool IsFolderOf(string name, string folder) =>
        name.Length > 0 && char.IsUpper(name[0]) && KebabCase(name) == folder;

    private static string KebabCase(string name)
    {
        var builder = new StringBuilder(name.Length + 4);
        for (var index = 0; index < name.Length; index++)
        {
            var current = name[index];
            if (char.IsUpper(current) && index > 0 && (char.IsLower(name[index - 1]) || char.IsDigit(name[index - 1])))
                builder.Append('-');

            builder.Append(char.ToLowerInvariant(current));
        }

        return builder.ToString();
    }

    private static UnknownKind Unknown(string relativeDirectory) =>
        new($"Directory '{relativeDirectory}' and its project name fit no known project kind.");
}
