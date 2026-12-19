using Microsoft.Extensions.Options;

namespace GameOver.Windows.Application.Server;

// These rules mirror the PublicBaseUrl validation of the server; the client cannot reference server code.
public sealed class ServerOptionsValidator : IValidateOptions<ServerOptions>
{
    private const string Key = $"{ServerOptions.SectionName}:{nameof(ServerOptions.BaseUrl)}";

    private readonly ServerAddressPolicy _policy;

    public ServerOptionsValidator(ServerAddressPolicy policy)
    {
        _policy = policy;
    }

    public ValidateOptionsResult Validate(string? name, ServerOptions options)
    {
        var problem = FindProblem(options.BaseUrl);
        return problem is null ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(problem);
    }

    private string? FindProblem(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return Message("is required");

        if (!Uri.TryCreate(value, UriKind.Absolute, out var uri))
            return Message("must be an absolute URL");

        return SchemeProblem(uri) ?? OriginProblem(uri);
    }

    private string? SchemeProblem(Uri uri)
    {
        if (uri.Scheme == Uri.UriSchemeHttps)
            return null;

        if (uri.Scheme == Uri.UriSchemeHttp)
            return _policy == ServerAddressPolicy.AllowHttp ? null : Message("must use https outside Development");

        return Message("must use the https scheme");
    }

    private static string? OriginProblem(Uri uri)
    {
        if (uri.UserInfo.Length > 0)
            return Message("must not contain user information");

        if (uri.AbsolutePath != "/")
            return Message("must be an origin without a path");

        if (uri.Query.Length > 0 || uri.Fragment.Length > 0)
            return Message("must not contain a query or a fragment");

        return null;
    }

    private static string Message(string rule) => $"{Key} {rule}.";
}
