namespace GameOver.Families.Domain.Families;

public static class FamilyTimeZone
{
    public static bool IsValid(string id) =>
        id.Length is > 0 and <= Family.TimeZoneMaxLength
        && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
        && zone.HasIanaId;
}
