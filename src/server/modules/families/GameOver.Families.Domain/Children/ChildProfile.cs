using System.Text.RegularExpressions;
using GameOver.BuildingBlocks.Contracts.Errors;
using GameOver.BuildingBlocks.Domain;

namespace GameOver.Families.Domain.Children;

public sealed partial class ChildProfile : AggregateRoot, IFamilyOwned, IAuditable
{
    public const int DisplayNameMaxLength = 40;
    public const int AvatarMaxLength = 32;

    private ChildProfile() { }

    public Guid FamilyId { get; private set; }

    public string DisplayName { get; private set; } = string.Empty;

    public string? Avatar { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset CreatedAt { get; private set; }

    // ReSharper disable once UnusedAutoPropertyAccessor.Local : written by AuditInterceptor through EF Core
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ChildProfileCreateResult Create(Guid familyId, string displayName, string? avatar)
    {
        var child = new ChildProfile { FamilyId = familyId };
        var result = child.Update(displayName, avatar);
        if (result is ValidationError invalid)
            return invalid;

        return child;
    }

    public ChildProfileUpdateResult Update(string displayName, string? avatar)
    {
        var trimmed = displayName.Trim();
        if (trimmed.Length is 0 or > DisplayNameMaxLength)
            return InvalidDisplayName();
        if (avatar is not null && (avatar.Length is 0 or > AvatarMaxLength || !AvatarPattern().IsMatch(avatar)))
            return InvalidAvatar();

        DisplayName = trimmed;
        Avatar = avatar;
        return this;
    }

    public bool BelongsTo(Guid familyId) => FamilyId == familyId;

    public void MarkRemoved() => RaiseDomainEvent(new ChildProfileRemovedDomainEvent(FamilyId, Id));

    private static ValidationError InvalidDisplayName() =>
        new([$"The display name must have 1 to {DisplayNameMaxLength} characters."]);

    private static ValidationError InvalidAvatar() =>
        new([$"The avatar key must have 1 to {AvatarMaxLength} lowercase ASCII letters, digits, or hyphens."]);

    [GeneratedRegex(@"\A[a-z0-9-]+\z")]
    private static partial Regex AvatarPattern();
}

public union ChildProfileCreateResult(ChildProfile, ValidationError);

public union ChildProfileUpdateResult(ChildProfile, ValidationError);
