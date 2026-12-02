using Attendance.Application.Accounts;
using Attendance.Application.Clocking;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;
using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts.ListShifts;

public sealed class ListShiftsHandler(IShiftViews views, IShiftScope scope, ITeamDirectory teams, IClockSettings settings, IAccountDirectory accounts)
    : IQueryHandler<ListShiftsQuery, ShiftListResult>
{
    public const int DefaultLimit = 100;
    public const int MostPerPage = 100;
    public const int LongestRangeDays = 31;

    public async Task<ShiftListResult> HandleAsync(ListShiftsQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var limit = query.Limit ?? DefaultLimit;
        if (limit is < 1 or > MostPerPage)
        {
            return new ShiftListRejected("limit");
        }

        if (query.To.DayNumber - query.From.DayNumber + 1 is < 1 or > LongestRangeDays)
        {
            return new ShiftListRejected("to");
        }

        ShiftCursor? after = null;
        if (query.After is { } text && !ShiftCursor.TryDecode(text, out after))
        {
            return new ShiftListRejected("after");
        }

        if (query.Mark is { } flag && !Enum.IsDefined(flag))
        {
            return new ShiftListRejected("flag");
        }

        EmployeeId? employee = null;
        if (query.EmployeeId is { } employeeId)
        {
            if (await scope.EmployeeAsync(query.Company, new EmployeeId(employeeId), cancellationToken) is not { } owner
                || !await ShiftScope.MayReadAsync(scope, query.Company, query.Actor, query.ActsAsAdmin, owner, cancellationToken))
            {
                return new ShiftListNotFound();
            }

            employee = owner.Employee;
        }

        if (query.TeamId is { } teamId
            && !await ShiftScope.ReachesTeamAsync(scope, teams, query.Company, query.Actor, query.ActsAsAdmin, new TeamId(teamId), cancellationToken))
        {
            return new ShiftListNotFound();
        }

        var filter = new ShiftFilter(employee, query.TeamId is { } team ? new TeamId(team) : null, query.From, query.To, query.Mark, after, limit + 1);
        var found = await views.ShiftsAsync(query.Company, new ShiftAudience(query.Actor, query.ActsAsAdmin), filter, cancellationToken);
        var page = found.Take(limit).ToList();
        return new ShiftsListed(new ShiftListPage(
            await ShiftListItems.NamedAsync(accounts, query.Company, page, cancellationToken),
            found.Count > limit ? ShiftCursor.After(page[^1]).Encode() : null,
            await CompanyZones.OfAsync(settings, query.Company, cancellationToken)));
    }
}
