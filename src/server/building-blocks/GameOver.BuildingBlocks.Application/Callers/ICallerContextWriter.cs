namespace GameOver.BuildingBlocks.Application.Callers;

public interface ICallerContextWriter
{
    void Initialize(Caller caller, IReadOnlyList<Guid> familyIds);
}
