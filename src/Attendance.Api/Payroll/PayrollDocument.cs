using System.Globalization;
using System.Text.Json.Nodes;
using Attendance.Application.Audit.ListAuditEvents;
using Microsoft.AspNetCore.OpenApi;
using Microsoft.OpenApi;

namespace Attendance.Api.Payroll;

public static class PayrollDocument
{
    public const string MonthPattern = "^[0-9]{4}-[0-9]{2}$";

    public static Task Document(OpenApiOperation operation, OpenApiOperationTransformerContext context, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(operation);

        foreach (var parameter in (operation.Parameters ?? []).OfType<OpenApiParameter>())
        {
            if (parameter.Schema is not OpenApiSchema schema)
            {
                continue;
            }

            switch (parameter.Name)
            {
                case "month":
                    schema.Pattern = MonthPattern;
                    break;
                case "year":
                    schema.Minimum = ListAuditEventsHandler.EarliestDay.Year.ToString(CultureInfo.InvariantCulture);
                    schema.Maximum = ListAuditEventsHandler.LatestDay.Year.ToString(CultureInfo.InvariantCulture);
                    break;
                case "format":
                    parameter.Required = true;
                    schema.Enum = [JsonValue.Create(PayrollCsv.Format), JsonValue.Create(PayrollXlsx.Format)];
                    break;
            }
        }

        return Task.CompletedTask;
    }
}
