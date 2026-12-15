using GameOver.Families.Application.Children.Models;
using GameOver.Families.Domain.Children;
using Riok.Mapperly.Abstractions;

namespace GameOver.Families.Application.Children;

[Mapper(RequiredMappingStrategy = RequiredMappingStrategy.Target)]
internal static partial class ChildProfileMapper
{
    public static partial ChildProfileModel ToModel(ChildProfile child);
}
