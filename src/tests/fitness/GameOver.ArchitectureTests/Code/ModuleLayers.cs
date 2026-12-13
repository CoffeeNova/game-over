using System.Collections.Concurrent;
using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed record ModuleLayer(string Module, string Layer);

public static class ModuleLayers
{
    private static readonly string[] _notModules = ["BuildingBlocks", "Shared", "Host", "Web", "Windows"];

    private static readonly ConcurrentDictionary<string, Regex> _patterns = new(StringComparer.Ordinal);

    /// <summary>The module of a namespace of the form <c>{namespaceRoot}.{Module}.{Layer}...</c>, or null.</summary>
    public static string? ModuleOf(string namespaceFullName, string namespaceRoot) =>
        LayerOf(namespaceFullName, namespaceRoot)?.Module;

    /// <summary>The module and layer of a namespace of the form <c>{namespaceRoot}.{Module}.{Layer}...</c>, or null.</summary>
    public static ModuleLayer? LayerOf(string namespaceFullName, string namespaceRoot) =>
        LayerOf(namespaceFullName, Pattern(namespaceRoot));

    /// <summary>
    /// Finds the (module, layer) pairs that have at least one type under <c>{namespaceRoot}.{Module}.{Layer}</c>.
    /// </summary>
    public static IReadOnlyList<ModuleLayer> Discover(Architecture architecture, string namespaceRoot)
    {
        var pattern = Pattern(namespaceRoot);
        var found = architecture
            .Types.Select(type => LayerOf(type.Namespace.FullName, pattern))
            .OfType<ModuleLayer>()
            .Distinct()
            .OrderBy(pair => pair.Module, StringComparer.Ordinal)
            .ThenBy(pair => pair.Layer, StringComparer.Ordinal)
            .ToList();

        return found.Count > 0
            ? found
            : throw new InvalidOperationException($"No module layers found under namespace root '{namespaceRoot}'.");
    }

    private static ModuleLayer? LayerOf(string namespaceFullName, Regex pattern) =>
        pattern.Match(namespaceFullName) is { Success: true } match
        && !_notModules.Contains(match.Groups["module"].Value)
            ? new ModuleLayer(match.Groups["module"].Value, match.Groups["layer"].Value)
            : null;

    private static Regex Pattern(string namespaceRoot) => _patterns.GetOrAdd(namespaceRoot, CreatePattern);

    private static Regex CreatePattern(string namespaceRoot) =>
        new(
            $@"^{Regex.Escape(namespaceRoot)}\.(?<module>[^.]+)\.(?<layer>{string.Join('|', ProjectClassifier.ServerLayers)})(\..*)?$",
            RegexOptions.None,
            TimeSpan.FromSeconds(5)
        );
}
