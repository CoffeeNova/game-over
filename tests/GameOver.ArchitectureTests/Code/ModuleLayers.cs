using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed record ModuleLayer(string Module, string Layer);

public static class ModuleLayers
{
    private static readonly string[] _notModules = ["BuildingBlocks", "Shared", "Host", "Web", "Windows"];

    /// <summary>The module of a namespace of the form <c>{namespaceRoot}.{Module}.{Layer}...</c>, or null.</summary>
    public static string? ModuleOf(string namespaceFullName, string namespaceRoot) =>
        Pattern(namespaceRoot) is var pattern
        && pattern.Match(namespaceFullName) is { Success: true } match
        && !_notModules.Contains(match.Groups["module"].Value)
            ? match.Groups["module"].Value
            : null;

    private static Regex Pattern(string namespaceRoot) =>
        new(
            $@"^{Regex.Escape(namespaceRoot)}\.(?<module>[^.]+)\.(?<layer>{string.Join('|', ProjectClassifier.ServerLayers)})(\..*)?$",
            RegexOptions.None,
            TimeSpan.FromSeconds(5)
        );

    /// <summary>
    /// Finds the (module, layer) pairs that have at least one type under <c>{namespaceRoot}.{Module}.{Layer}</c>.
    /// </summary>
    public static IReadOnlyList<ModuleLayer> Discover(Architecture architecture, string namespaceRoot)
    {
        var layers = string.Join('|', ProjectClassifier.ServerLayers);
        var pattern = new Regex(
            $@"^{Regex.Escape(namespaceRoot)}\.(?<module>[^.]+)\.(?<layer>{layers})(\..*)?$",
            RegexOptions.None,
            TimeSpan.FromSeconds(5)
        );

        var found = architecture
            .Types.Select(type => pattern.Match(type.Namespace.FullName))
            .Where(match => match.Success && !_notModules.Contains(match.Groups["module"].Value))
            .Select(match => new ModuleLayer(match.Groups["module"].Value, match.Groups["layer"].Value))
            .Distinct()
            .OrderBy(pair => pair.Module, StringComparer.Ordinal)
            .ThenBy(pair => pair.Layer, StringComparer.Ordinal)
            .ToList();

        return found.Count > 0
            ? found
            : throw new InvalidOperationException($"No module layers found under namespace root '{namespaceRoot}'.");
    }
}
