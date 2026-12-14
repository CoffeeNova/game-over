using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public static partial class CodeRules
{
    private const string EntityFullName = "GameOver.BuildingBlocks.Domain.Entity";
    private const string IdPropertyName = "Id";

    // Matched by method name, as for IgnoreQueryFilters: the same names come from EF Core, Npgsql, and SQL Server.
    private static readonly Regex _databaseGeneratedKeyMethod = new(
        @"^(ValueGeneratedOnAdd|UseIdentityColumn|UseIdentityAlwaysColumn|UseIdentityByDefaultColumn|UseSerialColumn|UseHiLo|UseSequence|HasDefaultValueSql)(<[^>]*>)?\(",
        RegexOptions.None,
        TimeSpan.FromSeconds(1)
    );

    /// <summary>
    /// A class in a module Domain namespace with a property named Id derives from the building block Entity, which
    /// creates the key in code (GUID v7).
    /// </summary>
    public static IReadOnlyList<Violation> EntityBaseViolations(Architecture architecture, string namespaceRoot) =>
        [
            .. RequireTypes(architecture)
                .Where(type => ModuleLayers.LayerOf(type.Namespace.FullName, namespaceRoot) is { Layer: "Domain" })
                .Where(type => !type.IsCompilerGenerated)
                .Where(HasIdProperty)
                .Where(type => !InheritsFrom(type, EntityFullName))
                .Select(type => new Violation(type.FullName, "has an Id property but does not derive from Entity.")),
        ];

    /// <summary>
    /// No server code asks the database to generate a key or a default value. Generated migration code (the Data.Migrations
    /// namespaces) is excluded: EF Core writes ValueGeneratedOnAdd into every snapshot for a property with a constant
    /// default, and the model configuration it comes from is scanned.
    /// </summary>
    public static IReadOnlyList<Violation> DatabaseGeneratedKeyViolations(Architecture architecture) =>
        CallViolations(
            architecture,
            type => !type.Namespace.FullName.EndsWith(".Data.Migrations", StringComparison.Ordinal),
            (_, call) => _databaseGeneratedKeyMethod.IsMatch(call.TargetMember.Name),
            string.Empty
        );

    private static bool HasIdProperty(IType type) =>
        type.Members.OfType<PropertyMember>().Any(property => property.Name.Split(' ', ':')[0] == IdPropertyName);
}
