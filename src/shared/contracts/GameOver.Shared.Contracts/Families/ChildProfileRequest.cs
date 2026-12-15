using System.ComponentModel.DataAnnotations;

namespace GameOver.Shared.Contracts.Families;

// These limits mirror the domain's ChildProfile limits; shared contracts cannot reference the domain.
public sealed record ChildProfileRequest(
    [property: Required, StringLength(40, MinimumLength = 1)] string DisplayName,
    [property: StringLength(32, MinimumLength = 1), RegularExpression("^[a-z0-9-]+$")] string? Avatar = null
);
