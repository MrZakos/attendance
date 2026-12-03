using Attendance.Application.Accounts;
using Attendance.Application.Clocking;
using Attendance.Application.Messaging;
using Attendance.Application.Paging;
using Attendance.Application.Shifts;
using Attendance.Domain.Identity;
using NodaTime;

namespace Attendance.Application.Audit.ListAuditEvents;

public sealed class ListAuditEventsHandler(IAuditReads reads, IClockSettings settings, IAccountDirectory accounts) : IQueryHandler<ListAuditEventsQuery, AuditListResult>
{
    public const int DefaultLimit = 100;
    public const int MostPerPage = 100;
    public const int LongestRangeDays = 31;
    public const int LongestFilter = 100;
    public static readonly DateOnly EarliestDay = new(2000, 1, 1);
    public static readonly DateOnly LatestDay = new(2999, 12, 31);

    public async Task<AuditListResult> HandleAsync(ListAuditEventsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var limit = query.Limit ?? DefaultLimit;
        if (limit is < 1 or > MostPerPage)
        {
            return new AuditListRejected("limit");
        }

        if (query.From < EarliestDay)
        {
            return new AuditListRejected("from");
        }

        if (query.To > LatestDay || query.To.DayNumber - query.From.DayNumber + 1 is < 1 or > LongestRangeDays)
        {
            return new AuditListRejected("to");
        }

        if (query.Actor is { Length: 0 or > LongestFilter })
        {
            return new AuditListRejected("actor");
        }

        if (query.Action is { Length: 0 or > LongestFilter })
        {
            return new AuditListRejected("action");
        }

        AuditCursor? after = null;
        if (query.After is { } text)
        {
            if (!TimeCursor.TryDecode(text, out var at, out var id))
            {
                return new AuditListRejected("after");
            }

            after = new AuditCursor(at, new AuditEventId(id));
        }

        var zone = DateTimeZoneProviders.Tzdb[await CompanyZones.OfAsync(settings, query.Company, cancellationToken)];
        var from = zone.AtStartOfDay(LocalDate.FromDateOnly(query.From)).ToDateTimeOffset();
        var until = zone.AtStartOfDay(LocalDate.FromDateOnly(query.To).PlusDays(1)).ToDateTimeOffset();
        var found = await reads.ListAsync(query.Company, new AuditFilter(from, until, query.Actor, query.Action, after, limit + 1), cancellationToken);
        var page = found.Take(limit).ToList();
        var names = await AccountNames.OfAsync(accounts, query.Company, page.Select(entry => AuditActors.UserOf(entry.Actor)).OfType<UserId>(), cancellationToken);
        return new AuditEventsListed(new AuditPage(
            [.. page.Select(entry => AuditActors.UserOf(entry.Actor) is { } user && names.TryGetValue(user, out var name) ? entry with { ActorName = name } : entry)],
            found.Count > limit ? TimeCursor.Encode(page[^1].At, page[^1].Id.Value) : null));
    }
}
