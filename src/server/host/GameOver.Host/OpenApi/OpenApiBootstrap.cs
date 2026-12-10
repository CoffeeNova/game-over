using System.Reflection;

namespace GameOver.Host.OpenApi;

/// <summary>
/// The API contract (ADR-0017): one OpenAPI document per API version, written to <c>src/server/host/openapi/</c> at
/// build time. The document is never served at runtime.
/// </summary>
internal static class OpenApiBootstrap
{
    public const string DocumentName = "v1";
    public const string RoutePrefix = "api/v1/";
    private const string DocumentTitle = "Game Over API";
    private const string GeneratorAssemblyName = "GetDocument.Insider";
    private const string PlaceholderConnectionString = "Host=openapi-generation";

    extension(WebApplicationBuilder builder)
    {
        /// <summary>
        /// Build-time generation starts the host without environment variables, so required options would fail
        /// validation. Only under the generator's entry assembly, settings get placeholders; the API never runs
        /// under it, so production validation is unchanged.
        /// </summary>
        public WebApplicationBuilder AddOpenApiGenerationPlaceholders()
        {
            if (Assembly.GetEntryAssembly()?.GetName().Name != GeneratorAssemblyName)
                return builder;

            builder.Configuration.AddInMemoryCollection([
                new("Database:ConnectionString", PlaceholderConnectionString),
                new("Identity:EmailVerification:PublicBaseUrl", "https://openapi-generation.invalid"),
                new("IdentityProvider:Authority", "https://openapi-generation.invalid"),
                new("IdentityProvider:Audience", "openapi-generation"),
                new("IdentityProvider:ParentClientId", "openapi-generation"),
                new("Notifications:Smtp:Host", "openapi-generation"),
                new("Notifications:Smtp:SenderAddress", "no-reply@openapi-generation.invalid"),
            ]);
            return builder;
        }
    }

    extension(IServiceCollection services)
    {
        public IServiceCollection AddGameOverOpenApi()
        {
            services.AddOpenApi(DocumentName, options =>
            {
                options.ShouldInclude = description =>
                    description.RelativePath?.StartsWith(RoutePrefix, StringComparison.Ordinal) == true;
                options.AddDocumentTransformer(
                    (document, _, _) =>
                    {
                        document.Info.Title = DocumentTitle;
                        document.Info.Version = DocumentName;
                        return Task.CompletedTask;
                    }
                );
            });
            return services;
        }
    }
}
