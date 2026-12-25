using Microsoft.AspNetCore.Builder;
using Microsoft.Net.Http.Headers;
using Microsoft.OpenApi;

namespace GameOver.Policies.Api.Limits;

// The header parameter stays nullable in C#, so that a missing header gets 428 and not a validation error.
internal static class PolicyOpenApi
{
    extension(RouteHandlerBuilder route)
    {
        public RouteHandlerBuilder DescribeETag() =>
            route.AddOpenApiOperationTransformer(
                (operation, _, _) =>
                {
                    AddETag(operation);
                    return Task.CompletedTask;
                }
            );

        public RouteHandlerBuilder DescribeIfMatch() =>
            route.AddOpenApiOperationTransformer(
                (operation, _, _) =>
                {
                    RequireIfMatch(operation);
                    return Task.CompletedTask;
                }
            );
    }

    private static void RequireIfMatch(OpenApiOperation operation)
    {
        var header = operation
            .Parameters!.OfType<OpenApiParameter>()
            .Single(parameter => parameter.Name == IfMatchHeader.Name);
        header.Required = true;
        header.Description = "The ETag of the last read.";
    }

    private static void AddETag(OpenApiOperation operation)
    {
        var response = (OpenApiResponse)operation.Responses!["200"];
        response.Headers ??= new Dictionary<string, IOpenApiHeader>();
        response.Headers[HeaderNames.ETag] = new OpenApiHeader
        {
            Description = $"The strong entity tag to send in {IfMatchHeader.Name} with the next save.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        };
    }
}
