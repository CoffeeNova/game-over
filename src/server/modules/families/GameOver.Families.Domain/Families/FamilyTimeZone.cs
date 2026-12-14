namespace GameOver.Families.Domain.Families;

internal static class FamilyTimeZone
{
    public static bool TryNormalize(string id, out string canonical)
    {
        if (
            id.Length is > 0 and <= Family.TimeZoneMaxLength
            && TimeZoneInfo.TryFindSystemTimeZoneById(id, out var zone)
            && zone.HasIanaId
        )
        {
            canonical = zone.Id;
            return true;
        }

        canonical = string.Empty;
        return false;
    }
}
