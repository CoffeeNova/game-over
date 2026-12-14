using System.ComponentModel.DataAnnotations;

namespace GameOver.Shared.Contracts.Families;

public sealed record CreateFamilyRequest(
    [property: Required, StringLength(60)] string Name,
    [property: Required, StringLength(64)] string TimeZone
);
