using GameOver.BuildingBlocks.Contracts.Errors;

namespace GameOver.BuildingBlocks.Api;

public static class ValidationProblems
{
    public static Dictionary<string, string[]> From(ValidationError error) =>
        new() { [string.Empty] = [.. error.Errors] };
}
