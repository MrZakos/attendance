using System.Globalization;
using System.Security.Claims;
using System.Text;
using Attendance.Api.Auth;
using Attendance.Api.RateLimiting;
using Attendance.Application.Clocking;
using Attendance.Application.Clocking.ClockIn;
using Attendance.Application.Clocking.ClockOut;
using Attendance.Application.Clocking.GetStatus;
using Attendance.Application.Clocking.GetTimesheet;
using Attendance.Application.Messaging;
using Attendance.Application.Tenancy;
using Attendance.Domain.Identity;

namespace Attendance.Api.Clocking;

public static class ClockingEndpoints
{
    private const string JsonContent = "application/json";
    private const string ProblemContent = "application/problem+json";

    public static RouteGroupBuilder MapClockingEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var me = api.MapGroup("/me").RequireAuthorization(Policies.CompanyMember).WithTags("Clocking");
        Describe(me.MapPost("/clock-in", ClockInAsync)).Produces<ShiftResponse>(StatusCodes.Status201Created);
        Describe(me.MapPost("/clock-out", ClockOutAsync)).Produces<ShiftResponse>();
        me.MapGet("/status", StatusAsync).Produces<StatusResponse>().ProducesProblem(StatusCodes.Status403Forbidden);
        me.MapGet("/timesheet", TimesheetAsync)
            .Produces<TimesheetResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status403Forbidden);
        return api;
    }

    private static RouteHandlerBuilder Describe(RouteHandlerBuilder action) => action
        .WithMetadata(ClockAction.Instance)
        .AddOpenApiOperationTransformer(IdempotencyKeyHeader.Document)
        .ProducesProblem(StatusCodes.Status400BadRequest)
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status422UnprocessableEntity)
        .ProducesProblem(StatusCodes.Status429TooManyRequests)
        .ProducesProblem(StatusCodes.Status503ServiceUnavailable);

    private static async Task<IResult> ClockInAsync(
        HttpRequest request,
        HttpResponse response,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<ClockInCommand, ClockOutcome> handler,
        ClockMetrics metrics,
        CancellationToken cancellationToken) =>
        IdempotencyKeyHeader.TryRead(request, out var key)
            ? Write(await handler.HandleAsync(new ClockInCommand(Company(tenants), SessionFacts.User(principal), key), cancellationToken), response)
            : MissingKey(metrics, ClockInHandler.Action);

    private static async Task<IResult> ClockOutAsync(
        HttpRequest request,
        HttpResponse response,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<ClockOutCommand, ClockOutcome> handler,
        ClockMetrics metrics,
        CancellationToken cancellationToken) =>
        IdempotencyKeyHeader.TryRead(request, out var key)
            ? Write(await handler.HandleAsync(new ClockOutCommand(Company(tenants), SessionFacts.User(principal), key), cancellationToken), response)
            : MissingKey(metrics, ClockOutHandler.Action);

    private static async Task<IResult> StatusAsync(
        ClaimsPrincipal principal,
        ITenantContext tenants,
        IQueryHandler<GetStatusQuery, StatusResult> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetStatusQuery(Company(tenants), SessionFacts.User(principal)), cancellationToken) switch
        {
            StatusView view => TypedResults.Ok(ClockViews.Status(view)),
            StatusNotAnEmployee => NotAnEmployee(),
        };

    private static async Task<IResult> TimesheetAsync(
        DateOnly from,
        DateOnly to,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        IQueryHandler<GetTimesheetQuery, TimesheetResult> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetTimesheetQuery(Company(tenants), SessionFacts.User(principal), from, to), cancellationToken) switch
        {
            TimesheetView view => TypedResults.Ok(ClockViews.Timesheet(view)),
            TimesheetRangeRejected rejected => Problems.InvalidField(rejected.Field, $"The range must run forwards and cover at most {GetTimesheetHandler.LongestRangeDays} days."),
            TimesheetNotAnEmployee => NotAnEmployee(),
        };

    private static IResult Write(ClockOutcome outcome, HttpResponse response) => outcome switch
    {
        ClockAnswered answered => TypedResults.Text(
            answered.Answer.Body,
            answered.Answer.StatusCode < StatusCodes.Status300MultipleChoices ? JsonContent : ProblemContent,
            Encoding.UTF8,
            answered.Answer.StatusCode),
        ClockRejected rejected => Reject(rejected, response),
    };

    private static IResult Reject(ClockRejected rejected, HttpResponse response)
    {
        if (rejected.RetryAfter is { } wait)
        {
            response.Headers.RetryAfter = ((int)Math.Ceiling(wait.TotalSeconds)).ToString(CultureInfo.InvariantCulture);
        }

        return Problems.Of(rejected.Status, rejected.Code, rejected.Title);
    }

    private static IResult MissingKey(ClockMetrics metrics, string action)
    {
        metrics.Record(action, ClockCodes.IdempotencyKeyRequired);
        return Problems.Of(StatusCodes.Status400BadRequest, ClockCodes.IdempotencyKeyRequired, $"Send a UUID in the {IdempotencyKeyHeader.Name} header.");
    }

    private static IResult NotAnEmployee() =>
        Problems.Of(StatusCodes.Status403Forbidden, ClockCodes.NotAnEmployee, "This account has no employee record.");

    private static TenantId Company(ITenantContext tenants) =>
        tenants.TenantId ?? throw new InvalidOperationException("The request has no company.");
}
