using System.Security.Claims;
using System.Text.Json;
using Attendance.Api.Auth;
using Attendance.Api.Clocking;
using Attendance.Application.Clocking;
using Attendance.Application.Corrections;
using Attendance.Application.Corrections.AddShift;
using Attendance.Application.Corrections.CorrectShift;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Corrections.VoidShift;
using Attendance.Application.Messaging;
using Attendance.Application.Shifts.GetPresence;
using Attendance.Application.Shifts.ListPeople;
using Attendance.Application.Shifts.ListShifts;
using Attendance.Application.Tenancy;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Accounts;
using Microsoft.AspNetCore.Http.HttpResults;

namespace Attendance.Api.Shifts;

public static class ShiftEndpoints
{
    public static RouteGroupBuilder MapShiftEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        var attendance = api.MapGroup("/attendance").WithTags("Shifts");
        attendance.MapGet("/presence", PresenceAsync)
            .RequireAuthorization(Policies.Manager)
            .Produces<PresenceResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        attendance.MapGet("/people", PeopleAsync)
            .RequireAuthorization(Policies.Manager)
            .Produces<PeopleResponse>();
        var shifts = attendance.MapGroup("/shifts");
        shifts.MapGet("/", ListAsync)
            .RequireAuthorization(Policies.Manager)
            .Produces<ShiftPageResponse>()
            .ProducesValidationProblem()
            .ProducesProblem(StatusCodes.Status404NotFound);
        Writes(shifts.MapPost("/", AddAsync))
            .AddOpenApiOperationTransformer(EntityTags.DocumentAnswer)
            .Produces<ShiftResponse>(StatusCodes.Status201Created);
        Versioned(Writes(shifts.MapPatch("/{id:guid}", CorrectAsync)));
        Versioned(Writes(shifts.MapPost("/{id:guid}/void", VoidAsync)));
        shifts.MapGet("/{id:guid}/history", HistoryAsync)
            .AddOpenApiOperationTransformer(EntityTags.DocumentAnswer)
            .RequireAuthorization(Policies.CompanyMember)
            .Produces<ShiftHistoryResponse>()
            .ProducesProblem(StatusCodes.Status404NotFound);
        return api;
    }

    private static RouteHandlerBuilder Writes(RouteHandlerBuilder endpoint) => endpoint
        .RequireAuthorization(Policies.Manager)
        .AddOpenApiOperationTransformer(IdempotencyKeyHeader.Document)
        .ProducesValidationProblem()
        .ProducesProblem(StatusCodes.Status403Forbidden)
        .ProducesProblem(StatusCodes.Status404NotFound)
        .ProducesProblem(StatusCodes.Status409Conflict)
        .ProducesProblem(StatusCodes.Status422UnprocessableEntity);

    private static RouteHandlerBuilder Versioned(RouteHandlerBuilder endpoint) => endpoint
        .AddOpenApiOperationTransformer(EntityTags.Document)
        .Produces<ShiftResponse>()
        .ProducesProblem(StatusCodes.Status412PreconditionFailed)
        .ProducesProblem(StatusCodes.Status428PreconditionRequired);

    private static async Task<IResult> ListAsync(
        DateOnly from,
        DateOnly to,
        Guid? employeeId,
        Guid? teamId,
        string? flag,
        string? after,
        int? limit,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        IQueryHandler<ListShiftsQuery, ShiftListResult> handler,
        CancellationToken cancellationToken)
    {
        if (!ShiftMarks.TryParse(flag, out var wanted))
        {
            return Problems.InvalidField("flag", ShiftMarks.Accepted);
        }

        var query = new ListShiftsQuery(tenants.RequiredCompany(), SessionFacts.User(principal), ActsAsAdmin(principal), employeeId, teamId, from, to, wanted, after, limit);
        return await handler.HandleAsync(query, cancellationToken) switch
        {
            ShiftsListed listed => TypedResults.Ok(ShiftListViews.Page(listed.Page)),
            ShiftListRejected { Field: "to" } => Problems.InvalidField("to", $"The range must run forwards and cover at most {ListShiftsHandler.LongestRangeDays} days."),
            ShiftListRejected rejected => Problems.InvalidField(rejected.Field, "This value is missing or not allowed."),
            ShiftListNotFound => Problems.NotFound("No such employee or team."),
        };
    }

    private static async Task<IResult> PresenceAsync(
        Guid? teamId,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        IQueryHandler<GetPresenceQuery, PresenceResult> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new GetPresenceQuery(tenants.RequiredCompany(), SessionFacts.User(principal), ActsAsAdmin(principal), teamId), cancellationToken) switch
        {
            PresenceListed listed => TypedResults.Ok(ShiftListViews.Presence(listed)),
            PresenceNotFound => Problems.NotFound("No such team."),
        };

    private static async Task<Ok<PeopleResponse>> PeopleAsync(
        ClaimsPrincipal principal,
        ITenantContext tenants,
        IQueryHandler<ListPeopleQuery, PeopleListed> handler,
        CancellationToken cancellationToken) =>
        TypedResults.Ok(ShiftListViews.People(
            await handler.HandleAsync(new ListPeopleQuery(tenants.RequiredCompany(), SessionFacts.User(principal), ActsAsAdmin(principal)), cancellationToken)));

    private static async Task<IResult> AddAsync(
        ManualShiftRequest request,
        HttpRequest httpRequest,
        HttpResponse response,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<AddShiftCommand, ShiftEditOutcome> handler,
        CancellationToken cancellationToken)
    {
        if (!IdempotencyKeyHeader.TryRead(httpRequest, out var key))
        {
            return MissingKey();
        }

        if (request.EmployeeId == Guid.Empty)
        {
            return Problems.InvalidField("employeeId", "Send the id of the employee.");
        }

        if (!ManualTimes.TryParse(request.Start, out var start))
        {
            return Problems.InvalidField("start", ManualTimes.Format);
        }

        if (!ManualTimes.TryParse(request.End, out var end))
        {
            return Problems.InvalidField("end", ManualTimes.Format);
        }

        var command = new AddShiftCommand(
            tenants.RequiredCompany(),
            SessionFacts.User(principal),
            ActsAsAdmin(principal),
            key,
            new EmployeeId(request.EmployeeId),
            start,
            end,
            request.Reason);
        return Write(await handler.HandleAsync(command, cancellationToken), response);
    }

    private static async Task<IResult> CorrectAsync(
        Guid id,
        ShiftCorrectionRequest request,
        HttpRequest httpRequest,
        HttpResponse response,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<CorrectShiftCommand, ShiftEditOutcome> handler,
        CancellationToken cancellationToken)
    {
        if (!IdempotencyKeyHeader.TryRead(httpRequest, out var key))
        {
            return MissingKey();
        }

        if (EntityTags.ExpectedVersion(httpRequest) is not { } version)
        {
            return Problems.PreconditionRequired();
        }

        if (!TryOptional(request.Start, out var start))
        {
            return Problems.InvalidField("start", ManualTimes.Format);
        }

        if (!TryOptional(request.End, out var end))
        {
            return Problems.InvalidField("end", ManualTimes.Format);
        }

        var command = new CorrectShiftCommand(
            tenants.RequiredCompany(),
            SessionFacts.User(principal),
            ActsAsAdmin(principal),
            key,
            new ShiftId(id),
            start,
            end,
            request.Reason,
            version);
        return Write(await handler.HandleAsync(command, cancellationToken), response);
    }

    private static async Task<IResult> VoidAsync(
        Guid id,
        ShiftVoidRequest request,
        HttpRequest httpRequest,
        HttpResponse response,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        ICommandHandler<VoidShiftCommand, ShiftEditOutcome> handler,
        CancellationToken cancellationToken)
    {
        if (!IdempotencyKeyHeader.TryRead(httpRequest, out var key))
        {
            return MissingKey();
        }

        if (EntityTags.ExpectedVersion(httpRequest) is not { } version)
        {
            return Problems.PreconditionRequired();
        }

        var command = new VoidShiftCommand(tenants.RequiredCompany(), SessionFacts.User(principal), ActsAsAdmin(principal), key, new ShiftId(id), request.Reason, version);
        return Write(await handler.HandleAsync(command, cancellationToken), response);
    }

    private static async Task<IResult> HistoryAsync(
        Guid id,
        HttpResponse response,
        ClaimsPrincipal principal,
        ITenantContext tenants,
        IQueryHandler<GetShiftHistoryQuery, ShiftHistoryResult> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(
            new GetShiftHistoryQuery(tenants.RequiredCompany(), SessionFacts.User(principal), ActsAsAdmin(principal), new ShiftId(id)),
            cancellationToken) switch
        {
            ShiftHistoryView view => Found(view, response),
            ShiftHistoryNotFound => Problems.NotFound("There is no such shift."),
        };

    private static Microsoft.AspNetCore.Http.HttpResults.Ok<ShiftHistoryResponse> Found(ShiftHistoryView view, HttpResponse response)
    {
        EntityTags.Write(response, view.Shift.Version);
        return TypedResults.Ok(ShiftHistoryViews.Response(view));
    }

    private static bool TryOptional(string? text, out ManualTime? time)
    {
        time = null;
        return text is null || ManualTimes.TryParse(text, out time);
    }

    private static bool ActsAsAdmin(ClaimsPrincipal principal) => principal.IsInRole(AccountRoles.CompanyAdmin);

    private static IResult Write(ShiftEditOutcome outcome, HttpResponse response)
    {
        if (outcome is ShiftEditAnswered { Answer: { StatusCode: < StatusCodes.Status300MultipleChoices } answer } && VersionIn(answer.Body) is { } version)
        {
            EntityTags.Write(response, version);
        }

        return outcome switch
        {
            ShiftEditAnswered answered => StoredAnswers.Write(answered.Answer),
            ShiftEditRejected rejected => Problems.Of(rejected.Status, rejected.Code, rejected.Title),
            ShiftEditInvalid invalid => Problems.InvalidValue(invalid.Field, invalid.Code, invalid.Title, invalid.Offsets),
        };
    }

    private static string? VersionIn(string body)
    {
        using var document = JsonDocument.Parse(body);
        return document.RootElement.TryGetProperty("version", out var version) ? version.GetString() : null;
    }

    private static IResult MissingKey() =>
        Problems.Of(StatusCodes.Status400BadRequest, ClockCodes.IdempotencyKeyRequired, $"Send a UUID in the {IdempotencyKeyHeader.Name} header.");
}
