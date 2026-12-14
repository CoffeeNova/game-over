using System.ComponentModel.DataAnnotations;

namespace GameOver.Shared.Contracts.Families;

// The limits repeat Family.NameMaxLength and Family.TimeZoneMaxLength: shared contracts cannot reference the domain.
public sealed record CreateFamilyRequest(
    [property: Required, StringLength(60)] string Name,
    [property: Required, StringLength(64)] string TimeZone
);
