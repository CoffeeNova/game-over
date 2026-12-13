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

    private static readonly Regex _optOutMemberName = new(
        @"^(AcrossFamilies(<[^>]*>)?|<AcrossFamilies>b__[0-9_]+)\(",
        RegexOptions.None,
        TimeSpan.FromSeconds(1)
    );

    private const string DbContextFullName = "Microsoft.EntityFrameworkCore.DbContext";
    private const string ModuleDbContextFullName = "GameOver.BuildingBlocks.Infrastructure.Persistence.ModuleDbContext";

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
        if (!architecture.Types.Any())
            throw new InvalidOperationException("The architecture contains no types.");

        return
        [
            .. architecture
                .Classes.Where(type => type.FullName != ModuleDbContextFullName)
                .Select(type => (Type: type, Chain: BaseChain(type)))
                .Where(item => item.Chain.Contains(DbContextFullName) && !item.Chain.Contains(ModuleDbContextFullName))
                .Select(item => new Violation(
                    item.Type.FullName,
                    "derives from DbContext but not from ModuleDbContext."
                )),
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
        var subjects = architecture.Types.ToList();
        if (subjects.Count == 0)
            throw new InvalidOperationException("The architecture contains no types.");

        var allowed = new Regex(
            $@"^{Regex.Escape(namespaceRoot)}\.BuildingBlocks\.Infrastructure(\..+)?$",
            RegexOptions.None,
            TimeSpan.FromSeconds(1)
        );
        return
        [
            .. subjects
                .Where(type => !allowed.IsMatch(type.Namespace.FullName))
                .SelectMany(type =>
                    type.Members.SelectMany(member => member.GetMethodCallDependencies())
                        .Where(call => _dbContextRegistrationName.IsMatch(call.TargetMember.Name))
                        .Select(call => new Violation(
                            type.FullName.Split('+')[0],
                            $"calls {call.TargetMember.FullName} outside BuildingBlocks Infrastructure."
                        ))
                )
                .Distinct(),
        ];
    }

    private static HashSet<string> BaseChain(Class type)
    {
        HashSet<string> chain = [];
        for (var current = type.BaseClass; current is not null; current = current.BaseClass)
            chain.Add(current.FullName);
        return chain;
    }

    public static IReadOnlyList<Violation> FamilyScopeOptOutViolations(Architecture architecture, string namespaceRoot)
    {
        var subjects = architecture.Types.ToList();
        if (subjects.Count == 0)
            throw new InvalidOperationException("The architecture contains no types.");

        var allowed = new Regex(
            $@"^{Regex.Escape(namespaceRoot)}\.(?!(BuildingBlocks|Host|Shared|Web|Windows)\.)[A-Za-z]+\.Infrastructure(\..+)?$",
            RegexOptions.None,
            TimeSpan.FromSeconds(1)
        );
        return
        [
            .. subjects
                .Where(type => !allowed.IsMatch(type.Namespace.FullName))
                .SelectMany(type =>
                    type.Members.SelectMany(member => member.GetMethodCallDependencies())
                        .Where(IsAcrossFamiliesCall)
                        .Select(call => new Violation(
                            type.FullName.Split('+')[0],
                            $"calls {call.TargetMember.FullName} outside module Infrastructure."
                        ))
                )
                .Distinct(),
        ];
    }

    private static bool IsAcrossFamiliesCall(MethodCallDependency call) =>
        IsFamilyScopeOptOutMember(call.TargetMember.DeclaringType.FullName, call.TargetMember.Name);

    private static bool IsFamilyScopeOptOutDefinition(IType type, MethodCallDependency call) =>
        IsFamilyScopeOptOutMember(type.FullName, call.OriginMember.Name);

    // ArchUnitNET names the method "AcrossFamilies(Microsoft.EntityFrameworkCore.DbSet`1<T>)"; a lambda or closure inside
    // it is "<AcrossFamilies>b__N(...)" in a nested type of FamilyScope.
    public static bool IsFamilyScopeOptOutMember(string typeFullName, string memberName) =>
        typeFullName.Split('+')[0] == FamilyScopeFullName && _optOutMemberName.IsMatch(memberName);

    /// <summary>
    /// No loaded type, in any namespace (including the global one), calls a method named IgnoreQueryFilters: the Ardalis
    /// specification builder extension and both EF Core overloads are matched by name. The only exemption is the opt-out
    /// FamilyScope.AcrossFamilies, matched by full name.
    /// </summary>
    public static IReadOnlyList<Violation> IgnoreQueryFiltersViolations(Architecture architecture)
    {
        var subjects = architecture.Types.ToList();
        if (subjects.Count == 0)
            throw new InvalidOperationException("The architecture contains no types.");

        return
        [
            .. subjects
                .SelectMany(type =>
                    type.Members.SelectMany(member => member.GetMethodCallDependencies())
                        .Where(call =>
                            call.TargetMember.Name.StartsWith(IgnoreQueryFiltersMethod, StringComparison.Ordinal)
                            && !IsFamilyScopeOptOutDefinition(type, call)
                        )
                        .Select(call => new Violation(
                            type.FullName.Split('+')[0],
                            $"calls {call.TargetMember.FullName}."
                        ))
                )
                .Distinct(),
        ];
    }
}
