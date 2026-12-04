using System.Text.Json.Nodes;
using Attendance.Application.Accounts;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Attendance.Api.Auth;

public static class AuthDocument
{
    public static Task Schema(OpenApiSchema schema, OpenApiSchemaTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(schema);
        ArgumentNullException.ThrowIfNull(context);

        if (context.JsonTypeInfo.Type == typeof(AuthEndpoints.SignInView)
            && schema.Properties is { } properties
            && properties.TryGetValue("next", out var next)
            && next is OpenApiSchema step)
        {
            step.Enum = [.. AuthEndpoints.SignInSteps.Select(name => (JsonNode)JsonValue.Create(name))];
        }

        if (context.JsonTypeInfo.Type == typeof(AuthEndpoints.DemoAccountView)
            && schema.Properties is { } demoProperties
            && demoProperties.TryGetValue("role", out var role)
            && role is OpenApiSchema roleSchema)
        {
            roleSchema.Enum = [.. Enum.GetNames<AccountRole>().Select(name => (JsonNode)JsonValue.Create(name))];
        }

        return Task.CompletedTask;
    }
}
