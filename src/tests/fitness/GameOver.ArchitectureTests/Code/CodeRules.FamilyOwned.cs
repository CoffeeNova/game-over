using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public static partial class CodeRules
{
    private const string FamilyOwnedMarkerFullName = "GameOver.BuildingBlocks.Domain.IFamilyOwned";
    private const string FamilyRootFullName = "GameOver.BuildingBlocks.Domain.IFamilyRoot";
    private const string DomainEventFullName = "GameOver.BuildingBlocks.Domain.IDomainEvent";
    private const string FamilyIdPropertyName = "FamilyId";
    private const string GuidFullName = "System.Guid";

    // The registry row is read before any caller exists to scope it (ADR-0024), so it is deliberately not family-owned.
    private static readonly HashSet<string> _familyIdWithoutMarker =
    [
        "GameOver.Identity.Domain.Devices.DeviceIdentity",
    ];

    /// <summary>
    /// A class in a module Domain namespace with a Guid property named FamilyId implements IFamilyOwned, because the
    /// family query filter is applied only to IFamilyOwned entities. Exceptions: the allowlisted type, and domain events
    /// that do not derive from Entity, because they are never persisted.
    /// </summary>
    public static IReadOnlyList<Violation> FamilyOwnedMarkerViolations(
        Architecture architecture,
        string namespaceRoot
    ) =>
        [
            .. RequireTypes(architecture)
                .Where(type => ModuleLayers.LayerOf(type.Namespace.FullName, namespaceRoot) is { Layer: "Domain" })
                .Where(type => !type.IsCompilerGenerated)
                .Where(HasGuidFamilyId)
                .Where(type => !IsFamilyOwned(type) && !IsFamilyOwnedExemption(type.FullName))
                .Where(type => !IsUnpersistedDomainEvent(type))
                .Select(type => new Violation(
                    type.FullName,
                    "has a Guid FamilyId but does not implement IFamilyOwned."
                )),
        ];

    /// <summary>
    /// Only types in the Families module Domain namespace implement IFamilyRoot, because a root extends the writable
    /// families of its caller (FamilyWriteGuard).
    /// </summary>
    public static IReadOnlyList<Violation> FamilyRootViolations(Architecture architecture, string namespaceRoot)
    {
        var allowed = new Regex(
            $@"^{Regex.Escape(namespaceRoot)}\.Families\.Domain(\..*)?$",
            RegexOptions.None,
            TimeSpan.FromSeconds(1)
        );
        return
        [
            .. RequireTypes(architecture)
                .Where(type => !type.IsCompilerGenerated)
                .Where(type => type.ImplementedInterfaces.Any(contract => contract.FullName == FamilyRootFullName))
                .Where(type => !allowed.IsMatch(type.Namespace.FullName))
                .Select(type => new Violation(
                    type.FullName,
                    "implements IFamilyRoot outside the Families module Domain namespace."
                )),
        ];
    }

    public static bool IsFamilyOwnedExemption(string typeFullName) => _familyIdWithoutMarker.Contains(typeFullName);

    private static bool HasGuidFamilyId(IType type) =>
        type
            .Members.OfType<PropertyMember>()
            .Any(property =>
                property.Name.Split(' ', ':')[0] == FamilyIdPropertyName && property.Type.FullName == GuidFullName
            );

    private static bool IsFamilyOwned(IType type) =>
        type.ImplementedInterfaces.Any(contract => contract.FullName == FamilyOwnedMarkerFullName);

    private static bool IsUnpersistedDomainEvent(IType type) =>
        type.ImplementedInterfaces.Any(contract => contract.FullName == DomainEventFullName)
        && !InheritsFrom(type, EntityFullName);
}
