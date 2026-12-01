using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public sealed record HandlerReference(string Origin, string Handler, bool Exempt);

public static partial class CodeRules
{
    private const string GeneratorName = "Mediator.SourceGenerator";

    private static readonly Regex _handlerInterface = new(
        "^I(Request|Command|Query|Notification|StreamRequest|StreamCommand|StreamQuery)Handler(`\\d+|<.*)?$",
        RegexOptions.None,
        TimeSpan.FromSeconds(5)
    );

    /// <summary>
    /// A Mediator handler of module M is not referenced outside <c>{namespaceRoot}.M.</c>. The only exemption is the
    /// registration code that Mediator.SourceGenerator emits into the host assembly.
    /// </summary>
    public static IReadOnlyList<Violation> HandlerReferenceViolations(
        Architecture architecture,
        string namespaceRoot,
        string hostAssemblyName
    ) =>
        [
            .. HandlerReferences(architecture, namespaceRoot, hostAssemblyName)
                .Where(reference => !reference.Exempt)
                .Select(reference => new Violation(reference.Origin, $"references handler {reference.Handler}.")),
        ];

    /// <summary>Every reference to a handler from outside its module, with the generated-code exemption applied.</summary>
    public static IReadOnlyList<HandlerReference> HandlerReferences(
        Architecture architecture,
        string namespaceRoot,
        string hostAssemblyName
    )
    {
        _ = ModuleLayers.Discover(architecture, namespaceRoot);
        HashSet<string> generated =
        [
            .. architecture
                .Types.Where(type => AssemblyName(type) == hostAssemblyName && IsGeneratedByMediator(type))
                .Select(type => type.FullName),
        ];

        List<HandlerReference> references = [];
        foreach (var handler in architecture.Classes.Where(IsHandler))
        {
            var module = ModuleLayers.ModuleOf(handler.Namespace.FullName, namespaceRoot);
            if (module is null)
            {
                continue;
            }

            var ownModule = $"{namespaceRoot}.{module}.";
            foreach (var origin in handler.BackwardsDependencies.Select(dependency => dependency.Origin).Distinct())
            {
                if (origin.FullName.StartsWith(ownModule, StringComparison.Ordinal))
                {
                    continue;
                }

                var outermost = origin.FullName.Split('+')[0];
                references.Add(new HandlerReference(origin.FullName, handler.FullName, generated.Contains(outermost)));
            }
        }

        return references;
    }

    private static bool IsHandler(Class type) =>
        type.ImplementedInterfaces.Any(@interface =>
            @interface.Namespace.FullName == "Mediator" && _handlerInterface.IsMatch(@interface.Name)
        );

    private static bool IsGeneratedByMediator(IType type) =>
        type.AttributeInstances.Any(attribute =>
            attribute.Type.Name == "GeneratedCodeAttribute"
            && attribute.AttributeArguments.Any(argument => argument.Value as string == GeneratorName)
        );

    private static string AssemblyName(IType type) => type.Assembly.Name.Split(',')[0];
}
