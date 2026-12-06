namespace GameOver.BuildingBlocks.Domain.Errors;

public sealed record ValidationError(IReadOnlyList<string> Errors) : IError;
