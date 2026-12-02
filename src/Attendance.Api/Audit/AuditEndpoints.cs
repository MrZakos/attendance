using System.Text.Json;
using Attendance.Api.Auth;
using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Messaging;
using Attendance.Application.Tenancy;

namespace Attendance.Api.Audit;

public static class AuditEndpoints
{
    public static RouteGroupBuilder MapAuditEndpoints(this RouteGroupBuilder api)
    {
        ArgumentNullException.ThrowIfNull(api);

        api.MapGet("/audit-events", ListAsync)
            .RequireAuthorization(Policies.CompanyAdmin)
            .WithTags("Audit")
            .Produces<AuditPageResponse>()
            .ProducesValidationProblem();
        return api;
    }

    private static async Task<IResult> ListAsync(
        DateOnly from,
        DateOnly to,
        string? actor,
        string? action,
        string? after,
        int? limit,
        ITenantContext tenants,
        IQueryHandler<ListAuditEventsQuery, AuditListResult> handler,
        CancellationToken cancellationToken) =>
        await handler.HandleAsync(new ListAuditEventsQuery(tenants.RequiredCompany(), from, to, actor, action, after, limit), cancellationToken) switch
        {
            AuditEventsListed listed => TypedResults.Ok(Page(listed.Page)),
            AuditListRejected { Field: "to" } => Problems.InvalidField("to", $"The range must run forwards and cover at most {ListAuditEventsHandler.LongestRangeDays} days."),
            AuditListRejected rejected => Problems.InvalidField(rejected.Field, "This value is missing or not allowed."),
        };

    private static AuditPageResponse Page(AuditPage page) =>
        new([.. page.Items.Select(entry => new AuditEventResponse(entry.Id.Value, entry.At, entry.Actor, entry.Action, entry.Entity, Parse(entry.Data), entry.CorrelationId))], page.Next);

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
