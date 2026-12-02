using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Attendance.Api.OpenApi;

public static class ProblemDocument
{
    public const string RetryAfter = "Retry-After";

    public static Task Schema(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        var type = context.JsonTypeInfo.Type;
        if (type != typeof(ProblemDetails) && type != typeof(HttpValidationProblemDetails))
        {
            return Task.CompletedTask;
        }

        schema.Properties ??= new Dictionary<string, IOpenApiSchema>(StringComparer.Ordinal);
        schema.Properties[Problems.CodeExtension] = new OpenApiSchema { Type = JsonSchemaType.String };
        schema.Required ??= new HashSet<string>(StringComparer.Ordinal);
        schema.Required.Add(Problems.CodeExtension);
        if (type == typeof(HttpValidationProblemDetails))
        {
            schema.Properties["offsets"] = Texts();
            schema.Properties["unknownTeams"] = Texts();
        }

        return Task.CompletedTask;
    }

    public static Task RetryAfterHeaders(OpenApiDocument document, OpenApiDocumentTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(document);

        var answers = (document.Paths ?? [])
            .SelectMany(path => path.Value.Operations?.Values ?? Enumerable.Empty<OpenApiOperation>())
            .SelectMany(operation => operation.Responses ?? [])
            .Where(answer => answer.Key is "429" or "503")
            .Select(answer => answer.Value)
            .OfType<OpenApiResponse>();
        foreach (var answer in answers)
        {
            answer.Headers ??= new Dictionary<string, IOpenApiHeader>(StringComparer.Ordinal);
            answer.Headers[RetryAfter] = new OpenApiHeader
            {
                Description = "Seconds to wait before trying again.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.Integer },
            };
        }

        return Task.CompletedTask;
    }

    private static OpenApiSchema Texts() => new() { Type = JsonSchemaType.Array, Items = new OpenApiSchema { Type = JsonSchemaType.String } };
}
