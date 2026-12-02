using Attendance.Api.Payroll;
using Microsoft.OpenApi;

namespace Attendance.Api.Tests;

public sealed class PayrollDocumentTests
{
    [Fact]
    public async Task TheContractNamesTheFormatsTheMonthPatternAndTheYears()
    {
        var operation = new OpenApiOperation
        {
            Parameters =
            [
                Parameter("month", JsonSchemaType.String),
                Parameter("year", JsonSchemaType.Integer),
                Parameter("format", JsonSchemaType.String),
            ],
        };

        await PayrollDocument.Document(operation, null!, TestContext.Current.CancellationToken);

        var parameters = operation.Parameters.OfType<OpenApiParameter>().ToDictionary(parameter => parameter.Name!, StringComparer.Ordinal);
        parameters["month"].Schema!.Pattern.ShouldBe(PayrollDocument.MonthPattern);
        parameters["year"].Schema!.Minimum.ShouldBe("2000");
        parameters["year"].Schema!.Maximum.ShouldBe("2999");
        parameters["format"].Required.ShouldBeTrue();
        parameters["format"].Schema!.Enum!.Select(value => value!.GetValue<string>()).ShouldBe([PayrollCsv.Format, PayrollXlsx.Format]);
    }

    private static OpenApiParameter Parameter(string name, JsonSchemaType type) =>
        new() { Name = name, In = ParameterLocation.Query, Schema = new OpenApiSchema { Type = type } };
}
