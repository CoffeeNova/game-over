namespace GameOver.Families.Api;

internal static class FamilyRoutes
{
    public const string Families = "/families";
    public const string Family = $"{Families}/{{familyId:guid}}";
}
