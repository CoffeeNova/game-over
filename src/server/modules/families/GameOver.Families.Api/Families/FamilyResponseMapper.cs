using GameOver.Families.Application.Families.Models;
using GameOver.Shared.Contracts.Families;
using Riok.Mapperly.Abstractions;

namespace GameOver.Families.Api.Families;

[Mapper]
internal static partial class FamilyResponseMapper
{
    public static partial FamilySummaryResponse ToResponse(FamilySummaryModel model);

    public static partial FamilyResponse ToResponse(FamilyModel model);
}
