using GameOver.BuildingBlocks.Contracts.Errors;
using Microsoft.Net.Http.Headers;

namespace GameOver.Policies.Api.Limits;

// Tags holds the strong tags without quotes. A weak tag never matches a strong comparison, so it is left out.
internal sealed record ExpectedTags(IReadOnlyList<string> Tags);

internal sealed record MissingIfMatchError : IError;

internal sealed record InvalidIfMatchError : IError;

internal union IfMatchResult(ExpectedTags, MissingIfMatchError, InvalidIfMatchError);

internal static class IfMatchHeader
{
    public const string Name = "If-Match";

    public static IfMatchResult Parse(string? value)
    {
        if (value is null)
            return new MissingIfMatchError();

        // "*" is refused, although HTTP allows it: it would switch the protection off.
        if (!EntityTagHeaderValue.TryParseStrictList([value], out var tags) || !AreEntityTags(tags))
            return new InvalidIfMatchError();

        return new ExpectedTags([.. tags.Where(tag => !tag.IsWeak).Select(tag => tag.Tag.Value![1..^1])]);
    }

    private static bool AreEntityTags(IList<EntityTagHeaderValue> tags) =>
        tags.Count > 0 && !tags.Contains(EntityTagHeaderValue.Any);
}
