using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using ArchUnitNET.Domain.Dependencies;
using ArchUnitNET.Domain.Extensions;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public static partial class CodeRules
{
    private const string IgnoreQueryFiltersMethod = "IgnoreQueryFilters(";
    private const string FamilyScopeFullName = "GameOver.BuildingBlocks.Infrastructure.Persistence.FamilyScope";
    private const string DbContextFullName = "Microsoft.EntityFrameworkCore.DbContext";
    private const string ModuleDbContextFullName = "GameOver.BuildingBlocks.Infrastructure.Persistence.ModuleDbContext";

    private static readonly Regex _optOutMemberName = new(
        @"^(AcrossFamilies(<[^>]*>)?|<AcrossFamilies>b__[0-9_]+)\(",
        RegexOptions.None,
        TimeSpan.FromSeconds(1)
    );

    private static readonly Regex _dbContextRegistrationName = new(
        @"^AddDbContext(Pool|Factory)?(<[^>]*>)?\(",
        RegexOptions.None,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// Every type that derives from DbContext also derives from ModuleDbContext, whose model customizer applies the
    /// family scope filter. ModuleDbContext itself is exempt by full name.
    /// </summary>
    public static IReadOnlyList<Violation> DbContextBaseViolations(Architecture architecture)
    {
        RequireTypes(architecture);
        return
        [
            .. architecture
                .Classes.Where(type => type.FullName != ModuleDbContextFullName && IsPlainDbContext(type))
                .Select(type => new Violation(type.FullName, "derives from DbContext but not from ModuleDbContext.")),
        ];
    }

    /// <summary>
    /// AddDbContext, AddDbContextPool, and AddDbContextFactory are called only from the BuildingBlocks Infrastructure
    /// project (AddModuleDbContext), so every context is registered with the model customizer.
    /// </summary>
    public static IReadOnlyList<Violation> DbContextRegistrationViolations(
        Architecture architecture,
        string namespaceRoot
    )
    {
        var allowed = new Regex(
            $@"^{Regex.Escape(namespaceRoot)}\.BuildingBlocks\.Infrastructure(\..+)?$",
            RegexOptions.None,
            TimeSpan.FromSeconds(1)
        );
        return CallViolations(
            architecture,
            type => !allowed.IsMatch(type.Namespace.FullName),
            (_, call) => _dbContextRegistrationName.IsMatch(call.TargetMember.Name),
            " outside BuildingBlocks Infrastructure"
        );
    }

    public static IReadOnlyList<Violation> FamilyScopeOptOutViolations(
        Architecture architecture,
        string namespaceRoot
    ) =>
        CallViolations(
            architecture,
            type => ModuleLayers.LayerOf(type.Namespace.FullName, namespaceRoot) is not { Layer: "Infrastructure" },
            (_, call) => IsAcrossFamiliesCall(call),
            " outside module Infrastructure"
        );

    // ArchUnitNET names the method "AcrossFamilies(Microsoft.EntityFrameworkCore.DbSet`1<T>)"; a lambda or closure inside
    // it is "<AcrossFamilies>b__N(...)" in a nested type of FamilyScope.
    public static bool IsFamilyScopeOptOutMember(string typeFullName, string memberName) =>
        typeFullName.Split('+')[0] == FamilyScopeFullName && _optOutMemberName.IsMatch(memberName);

    /// <summary>
    /// No loaded type, in any namespace (including the global one), calls a method named IgnoreQueryFilters: the Ardalis
    /// specification builder extension and both EF Core overloads are matched by name. The only exemption is the opt-out
    /// FamilyScope.AcrossFamilies, matched by full name.
    /// </summary>
    public static IReadOnlyList<Violation> IgnoreQueryFiltersViolations(Architecture architecture) =>
        CallViolations(
            architecture,
            _ => true,
            (type, call) =>
                call.TargetMember.Name.StartsWith(IgnoreQueryFiltersMethod, StringComparison.Ordinal)
                && !IsFamilyScopeOptOutDefinition(type, call),
            string.Empty
        );

    private static IReadOnlyList<Violation> CallViolations(
        Architecture architecture,
        Func<IType, bool> isScanned,
        Func<IType, MethodCallDependency, bool> isForbidden,
        string location
    ) =>
        [
            .. RequireTypes(architecture)
                .Where(isScanned)
                .SelectMany(type =>
                    type.Members.SelectMany(member => member.GetMethodCallDependencies())
                        .Where(call => isForbidden(type, call))
                        .Select(call => new Violation(
                            type.FullName.Split('+')[0],
                            $"calls {call.TargetMember.FullName}{location}."
                        ))
                )
                .Distinct(),
        ];

    private static bool IsPlainDbContext(Class type) =>
        type.BaseClass is { } baseClass
        && InheritsFrom(baseClass, DbContextFullName)
        && !InheritsFrom(baseClass, ModuleDbContextFullName);

    private static bool IsAcrossFamiliesCall(MethodCallDependency call) =>
        IsFamilyScopeOptOutMember(call.TargetMember.DeclaringType.FullName, call.TargetMember.Name);

    private static bool IsFamilyScopeOptOutDefinition(IType type, MethodCallDependency call) =>
        IsFamilyScopeOptOutMember(type.FullName, call.OriginMember.Name);
}
