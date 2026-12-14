using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.Families.Domain.Families;

public sealed class Family : AggregateRoot, IFamilyRoot, IAuditable
{
    public const int NameMaxLength = 60;
    public const int TimeZoneMaxLength = 64;

    private readonly List<FamilyMember> _members = [];

    private Family() { }

    public string Name { get; private set; } = string.Empty;

    public string TimeZone { get; private set; } = string.Empty;

    // Equal to Id: the stored column lets the family query filter and the write guard treat the family like any
    // other family-owned row.
    public Guid FamilyId { get; private set; }

    public IReadOnlyList<FamilyMember> Members => _members;

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset CreatedAt { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset UpdatedAt { get; private set; }

    public static FamilyCreateResult Create(string name, string timeZone, Guid ownerParentId)
    {
        var trimmed = name.Trim();
        if (trimmed.Length is 0 or > NameMaxLength)
            return InvalidName();
        if (!FamilyTimeZone.TryNormalize(timeZone, out var canonicalTimeZone))
            return InvalidTimeZone();

        var family = new Family { Name = trimmed, TimeZone = canonicalTimeZone };
        family.FamilyId = family.Id;
        family._members.Add(FamilyMember.Create(family.Id, ownerParentId, FamilyRole.Owner));
        return family;
    }

    private static ValidationError InvalidName() =>
        new([$"The family name must have 1 to {NameMaxLength} characters."]);

    private static ValidationError InvalidTimeZone() => new(["The time zone must be an IANA time zone ID."]);
}

public union FamilyCreateResult(Family, ValidationError);
