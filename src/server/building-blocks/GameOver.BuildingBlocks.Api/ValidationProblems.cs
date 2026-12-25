using GameOver.BuildingBlocks.Contracts.Errors;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Http.HttpResults;

namespace GameOver.BuildingBlocks.Api;

public static class ValidationProblems
{
    public static ValidationProblem From(ValidationError error) => Of(string.Empty, error.Errors);

    public static ValidationProblem Of(string field, params IEnumerable<string> errors) =>
        TypedResults.ValidationProblem(new Dictionary<string, string[]> { [field] = [.. errors] });
}
