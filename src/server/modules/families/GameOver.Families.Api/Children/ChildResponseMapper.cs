using GameOver.Families.Application.Children.Models;
using GameOver.Shared.Contracts.Families;
using Riok.Mapperly.Abstractions;

namespace GameOver.Families.Api.Children;

[Mapper]
internal static partial class ChildResponseMapper
{
    public static partial ChildProfileResponse ToResponse(ChildProfileModel model);
}
