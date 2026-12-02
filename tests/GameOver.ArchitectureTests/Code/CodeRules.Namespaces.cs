using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public static partial class CodeRules
{
    /// <summary>
    /// Every type of a layer assembly (<c>{namespaceRoot}.{Module}.{Layer}</c>, building blocks included) lives in the
    /// namespace of that assembly. The namespace-based rules would otherwise skip a type placed in a foreign namespace.
    /// </summary>
    public static IReadOnlyList<Violation> AssemblyNamespaceViolations(Architecture architecture, string namespaceRoot)
    {
        var layerAssembly = new Regex(
            $@"^{Regex.Escape(namespaceRoot)}\.[^.]+\.({string.Join('|', ProjectClassifier.ServerLayers)})$",
            RegexOptions.None,
            TimeSpan.FromSeconds(5)
        );
        return AssemblyNamespaceViolations(architecture, layerAssembly.IsMatch);
    }

    /// <summary>The same rule for the assemblies whose simple name satisfies <paramref name="isLayerAssembly"/>.</summary>
    public static IReadOnlyList<Violation> AssemblyNamespaceViolations(
        Architecture architecture,
        Func<string, bool> isLayerAssembly
    )
    {
        var checkedAssemblies = architecture
            .Assemblies.Select(assembly => assembly.Name.Split(',')[0])
            .Where(isLayerAssembly)
            .ToHashSet();
        if (checkedAssemblies.Count == 0)
            throw new InvalidOperationException("No layer assemblies found.");

        return
        [
            .. architecture
                .Types.Where(type => checkedAssemblies.Contains(AssemblyName(type)))
                .Where(type => !IsInsideAssemblyNamespace(AssemblyName(type), type.Namespace.FullName))
                .Select(type => new Violation(
                    type.FullName,
                    $"is in namespace '{type.Namespace.FullName}', outside its assembly {AssemblyName(type)}."
                )),
        ];
    }

    public static bool IsInsideAssemblyNamespace(string assemblyName, string namespaceFullName) =>
        namespaceFullName == assemblyName || namespaceFullName.StartsWith(assemblyName + ".", StringComparison.Ordinal);
}
