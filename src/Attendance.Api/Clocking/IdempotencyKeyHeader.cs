using System.Globalization;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Attendance.Api.Clocking;

public static class IdempotencyKeyHeader
{
    public const string Name = "Idempotency-Key";

    public static bool TryRead(HttpRequest request, out Guid key)
    {
        ArgumentNullException.ThrowIfNull(request);

        key = Guid.Empty;
        return request.Headers.TryGetValue(Name, out var values)
            && values.Count == 1
            && Guid.TryParse(values[0], CultureInfo.InvariantCulture, out key)
            && key != Guid.Empty;
    }

    public static Task Document(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        operation.Parameters ??= [];
        operation.Parameters.Add(new OpenApiParameter
        {
            Name = Name,
            In = ParameterLocation.Header,
            Required = true,
            Description = "A new UUID for each action; a retry of the same action sends the same UUID.",
            Schema = new OpenApiSchema { Type = JsonSchemaType.String, Format = "uuid" },
        });
        return Task.CompletedTask;
    }
}
