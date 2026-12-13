using System.Text.RegularExpressions;
using ArchUnitNET.Domain;
using GameOver.ArchitectureTests.Graph;

namespace GameOver.ArchitectureTests.Code;

public static partial class CodeRules
{
    private const string FamilyOwnedMarkerFullName = "GameOver.BuildingBlocks.Domain.IFamilyOwned";
    private const string FamilyIdPropertyName = "FamilyId";
    private const string GuidFullName = "System.Guid";

    private static readonly Regex _moduleDomainNamespace = new(
        @"^GameOver\.(?!BuildingBlocks\.)[A-Za-z]+\.Domain(\..+)?$",
        RegexOptions.None,
        TimeSpan.FromSeconds(1)
    );

    // The registry row is read before any caller exists to scope it (ADR-0024), so it is deliberately not family-owned.
    private static readonly HashSet<string> _familyIdWithoutMarker =
    [
        "GameOver.Identity.Domain.Devices.DeviceIdentity",
    ];

    /// <summary>
    /// A class in a module Domain namespace with a Guid property named FamilyId implements IFamilyOwned, because the
    /// family query filter is applied only to IFamilyOwned entities. The only exception is the allowlisted type.
    /// </summary>
    public static IReadOnlyList<Violation> FamilyOwnedMarkerViolations(Architecture architecture)
    {
        var subjects = architecture.Types.ToList();
        if (subjects.Count == 0)
            throw new InvalidOperationException("The architecture contains no types.");

        return
        [
            .. subjects
                .Where(type => _moduleDomainNamespace.IsMatch(type.Namespace.FullName))
                .Where(type => !type.IsCompilerGenerated)
                .Where(HasGuidFamilyId)
                .Where(type => !IsFamilyOwned(type) && !IsFamilyOwnedExemption(type.FullName))
                .Select(type => new Violation(
                    type.FullName,
                    "has a Guid FamilyId but does not implement IFamilyOwned."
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
}
