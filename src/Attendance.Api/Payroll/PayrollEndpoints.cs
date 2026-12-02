using Attendance.Api.Auth;
using Attendance.Application.Corrections;

namespace Attendance.Api.Payroll;

public static class PayrollEndpoints
{
    public const string SampleNote = "Sample answer: nothing is stored and no month is ever locked (owner decision 2026-12-02).";
    public const string FormatRule = $"Use {PayrollCsv.Format} or {PayrollXlsx.Format}.";

    public static RouteGroupBuilder MapPayrollEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var months = api.MapGroup("/months")
            .RequireAuthorization(Policies.CompanyAdmin)
            .WithTags("Payroll")
            .AddOpenApiOperationTransformer(PayrollDocument.Document);
        months.MapGet("/", List).WithDescription(SampleNote).Produces<PayrollMonthResponse[]>().ProducesValidationProblem();
        months.MapPost("/{month}/lock", Lock).WithDescription(SampleNote).Produces<PayrollMonthResponse>().ProducesValidationProblem();
        months.MapPost("/{month}/reopen", Reopen).WithDescription(SampleNote).Produces<PayrollMonthResponse>().ProducesValidationProblem();
        months.MapGet("/{month}/export", Export)
            .WithDescription(SampleNote)
            .Produces<Stream>(StatusCodes.Status200OK, PayrollCsv.MediaType, PayrollXlsx.MediaType)
            .ProducesValidationProblem();
        return api;
    }

    private static IResult List(int year) =>
        PayrollMonths.IsYear(year)
            ? TypedResults.Ok(Enumerable.Range(1, 12).Select(month => Status(new DateOnly(year, month, 1), PayrollMonthStatus.Open)).ToArray())
            : Problems.InvalidField("year", PayrollMonths.YearRule);

    private static IResult Lock(string month) =>
        PayrollMonths.TryParse(month, out var first)
            ? TypedResults.Ok(Status(first, PayrollMonthStatus.Locked))
            : Problems.InvalidField("month", PayrollMonths.MonthRule);

    private static IResult Reopen(string month, ReopenMonthRequest request)
    {
        if (!PayrollMonths.TryParse(month, out var first))
        {
            return Problems.InvalidField("month", PayrollMonths.MonthRule);
        }

        if (CorrectionSteps.Reason(request.Reason) is null)
        {
            var invalid = CorrectionSteps.ReasonMissing();
            return Problems.InvalidValue(invalid.Field, invalid.Code, invalid.Title, invalid.Offsets);
        }

        return TypedResults.Ok(Status(first, PayrollMonthStatus.Open));
    }

    private static IResult Export(string month, string? format)
    {
        if (!PayrollMonths.TryParse(month, out var first))
        {
            return Problems.InvalidField("month", PayrollMonths.MonthRule);
        }

        var name = "payroll-sample-" + PayrollMonths.Text(first);
        return format switch
        {
            PayrollCsv.Format => TypedResults.File(PayrollCsv.Write(PayrollSample.For(first)), PayrollCsv.ContentType, $"{name}.{PayrollCsv.Format}"),
            PayrollXlsx.Format => TypedResults.File(PayrollXlsx.Write(PayrollSample.For(first)), PayrollXlsx.MediaType, $"{name}.{PayrollXlsx.Format}"),
            _ => Problems.InvalidField("format", FormatRule),
        };
    }

    private static PayrollMonthResponse Status(DateOnly month, PayrollMonthStatus status) => new(PayrollMonths.Text(month), status);
}
