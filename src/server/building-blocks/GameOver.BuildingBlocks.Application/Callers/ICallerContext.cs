namespace GameOver.BuildingBlocks.Application.Callers;

public interface ICallerContext
{
    Caller Caller { get; }

    IReadOnlyList<Guid> FamilyIds { get; }
}
