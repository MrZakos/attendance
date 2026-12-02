using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Attendance.Api;

public static class EntityTags
{
    private const string AnyVersion = "*";

    public static string? ExpectedVersion(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ifMatch = request.Headers.IfMatch.ToString().Trim();
        return ifMatch.Length == 0 || string.Equals(ifMatch, AnyVersion, StringComparison.Ordinal) ? null : ifMatch.Trim('"');
    }

    public static void Write(HttpResponse response, string version)
    {
        ArgumentNullException.ThrowIfNull(response);

        response.Headers.ETag = $"\"{version}\"";
    }

    public static Task Document(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = "If-Match",
            In = ParameterLocation.Header,
            Required = true,
            Description = "The ETag from your last read; * counts as missing.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String },
        });
        return DocumentAnswer(operation, context, cancellationToken);
    }

    public static Task DocumentAnswer(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        var answers = (operation.Responses ?? []).Where(answer => answer.Key.StartsWith('2')).Select(answer => answer.Value).OfType<OpenApiResponse>();
        foreach (var answer in answers)
        {
            answer.Headers ??= new Dictionary<string, IOpenApiHeader>(StringComparer.Ordinal);
            answer.Headers["ETag"] = new OpenApiHeader
            {
                Description = "The version to send back in If-Match.",
                Schema = new OpenApiSchema { Type = JsonSchemaType.String },
            };
        }

        return Task.CompletedTask;
    }
}
