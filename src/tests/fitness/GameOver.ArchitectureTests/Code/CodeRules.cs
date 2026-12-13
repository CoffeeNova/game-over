using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Extensions;
using ArchUnitNET.Fluent;
using ArchUnitNET.Fluent.Conditions;
using ArchUnitNET.Fluent.Syntax.Elements.Types;
using GameOver.ArchitectureTests.Graph;
using static ArchUnitNET.Fluent.ArchRuleDefinition;

namespace GameOver.ArchitectureTests.Code;

public static partial class CodeRules
{
    private const string AnyLayerOfOtherModule = "(Domain|Application|Infrastructure|Api|Contracts)";
    private const string NoTypesMessage = "The architecture contains no types.";

    public static IReadOnlyList<Violation> LayerDependencyViolations(Architecture architecture, string namespaceRoot)
    {
        List<Violation> violations = [];
        foreach (var (module, layer) in ModuleLayers.Discover(architecture, namespaceRoot))
        {
            var forbidden = layer switch
            {
                "Domain" => Alternatives(
                    "Microsoft.EntityFrameworkCore",
                    "Microsoft.AspNetCore",
                    "Ardalis.Specification",
                    "Mediator"
                )
                    + "|"
                    + OtherModules(namespaceRoot, module, AnyLayerOfOtherModule),
                "Application" => Alternatives("Microsoft.EntityFrameworkCore", "Microsoft.AspNetCore", "Npgsql")
                    + "|"
                    + OtherModules(namespaceRoot, module, "(Domain|Application|Infrastructure|Api)"),
                "Api" or "Infrastructure" => OtherModules(namespaceRoot, module, AnyLayerOfOtherModule),
                _ => null,
            };
            if (forbidden is null)
                continue;

            var rule = Types()
                .That()
                .ResideInNamespaceMatching(LayerNamespace(namespaceRoot, module, layer))
                .Should()
                .NotDependOnAnyTypesThat()
                .ResideInNamespaceMatching(forbidden);
            violations.AddRange(Evaluate(rule, architecture));
        }

        return violations;
    }

    public static IReadOnlyList<Violation> ApiInfrastructureViolations(Architecture architecture, string namespaceRoot)
    {
        List<Violation> violations = [];
        foreach (
            var (module, _) in ModuleLayers.Discover(architecture, namespaceRoot).Where(pair => pair.Layer == "Api")
        )
        {
            // Real Api projects may hold only Bootstrap types, so an empty subject set is legitimate here.
            var rule = Types()
                .That()
                .ResideInNamespaceMatching(LayerNamespace(namespaceRoot, module, "Api"))
                .And()
                .DoNotResideInNamespaceMatching(LayerNamespace(namespaceRoot, module, @"Api\.Bootstrap"))
                .Should()
                .NotDependOnAnyTypesThat()
                .ResideInNamespaceMatching(InfrastructureNamespaces(namespaceRoot, module))
                .WithoutRequiringPositiveResults();
            violations.AddRange(Evaluate(rule, architecture));
        }

        return violations;
    }

    public static IReadOnlyList<Violation> ProviderAdapterViolations(Architecture architecture, string namespaceRoot)
    {
        var adapter = $@"^{Regex.Escape(namespaceRoot)}\..+\.Zitadel(\..*)?$";
        var bootstrap = $@"^{Regex.Escape(namespaceRoot)}\.[^.]+\.Infrastructure\.Bootstrap(\..*)?$";
        var rule = Types()
            .That()
            .DoNotResideInNamespaceMatching(adapter)
            .And()
            .DoNotResideInNamespaceMatching(bootstrap)
            .Should()
            .NotDependOnAnyTypesThat()
            .ResideInNamespaceMatching(adapter);
        return [.. Evaluate(rule, architecture)];
    }

    public static IReadOnlyList<Violation> OutboundHttpViolations(Architecture architecture, string namespaceRoot)
    {
        var moduleCode = $@"^{Regex.Escape(namespaceRoot)}\.(?!BuildingBlocks\.)[^.]+\..+$";
        return
        [
            .. Evaluate(MessageTypeRule(moduleCode), architecture),
            .. Evaluate(ClientCallRule(moduleCode), architecture),
        ];
    }

    // ArchUnitNET cannot say "not assignable to an external type", so the handler check is a custom predicate.
    private static GivenTypesConjunction ModuleTypesExceptHandlers(string moduleCode) =>
        Types()
            .That()
            .ResideInNamespaceMatching(moduleCode)
            .And()
            .FollowCustomPredicate(type => !IsDelegatingHandler(type), "are not DelegatingHandlers");

    private static ArchRule<IType> MessageTypeRule(string moduleCode) =>
        ModuleTypesExceptHandlers(moduleCode)
            .Should()
            .NotDependOnAnyTypesThat()
            .HaveFullNameMatching(@"^System\.Net\.Http\.Http(Request|Response)Message$")
            .WithoutRequiringPositiveResults();

    private static ArchRule<IType> ClientCallRule(string moduleCode) =>
        ModuleTypesExceptHandlers(moduleCode)
            .Should()
            .FollowCustomCondition(
                type => new ConditionResult(
                    type,
                    !CallsHttpClientMember(type),
                    "calls HttpClient or HttpMessageInvoker"
                ),
                "not call HttpClient or HttpMessageInvoker members"
            )
            .WithoutRequiringPositiveResults();

    private static bool CallsHttpClientMember(IType type) =>
        type
            .Members.SelectMany(member => member.GetMethodCallDependencies())
            .Any(call =>
                call.TargetMember.DeclaringType.FullName
                    is "System.Net.Http.HttpClient"
                        or "System.Net.Http.HttpMessageInvoker"
            );

    private static bool IsDelegatingHandler(IType type) => InheritsFrom(type, "System.Net.Http.DelegatingHandler");

    // Includes the type itself.
    private static bool InheritsFrom(IType type, string baseFullName)
    {
        for (var current = type as Class; current is not null; current = current.BaseClass)
        {
            if (current.FullName == baseFullName)
                return true;
        }

        return false;
    }

    private static List<IType> RequireTypes(Architecture architecture)
    {
        var types = architecture.Types.ToList();
        return types.Count > 0 ? types : throw new InvalidOperationException(NoTypesMessage);
    }

    private static string Alternatives(params string[] namespaces) =>
        $@"^({string.Join('|', namespaces.Select(Regex.Escape))})(\..*)?$";

    private static string OtherModules(string namespaceRoot, string module, string layers) =>
        $@"^{Regex.Escape(namespaceRoot)}\.(?!{Regex.Escape(module)}\.)(?!BuildingBlocks\.)(?!Shared\.)[^.]+\.{layers}(\..*)?$";

    // Api may not use the module's own Infrastructure nor the shared one (building block) outside Bootstrap.
    private static string InfrastructureNamespaces(string namespaceRoot, string module) =>
        $@"^{Regex.Escape(namespaceRoot)}\.({Regex.Escape(module)}|BuildingBlocks)\.Infrastructure(\..*)?$";

    private static string LayerNamespace(string namespaceRoot, string module, string layer) =>
        $@"^{Regex.Escape(namespaceRoot)}\.{Regex.Escape(module)}\.{layer}(\..*)?$";

    private static IEnumerable<Violation> Evaluate(IArchRule rule, Architecture architecture) =>
        rule.Evaluate(architecture)
            .Where(result => !result.Passed)
            .Select(result => new Violation(Describe(result.EvaluatedObject), result.Description));

    private static string Describe(object evaluated) =>
        evaluated switch
        {
            IType type => type.FullName,
            _ => evaluated.ToString() ?? string.Empty,
        };
}
