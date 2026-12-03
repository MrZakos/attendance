using Attendance.Application.Accounts;
using Attendance.Application.Messaging;

namespace Attendance.Application.Shifts.ListPeople;

public sealed class ListPeopleHandler(IShiftViews views, IAccountDirectory accounts) : IQueryHandler<ListPeopleQuery, PeopleListed>
{
    public async Task<PeopleListed> HandleAsync(ListPeopleQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var reach = await views.ReachAsync(query.Company, new ShiftAudience(query.Actor, query.ActsAsAdmin), cancellationToken);
        var names = await AccountNames.OfAsync(accounts, query.Company, reach.Employees.Select(employee => employee.User), cancellationToken);
        return new PeopleListed(
            reach.Teams,
            [.. reach.Employees.Select(employee => new ReachablePerson(
                employee.Employee,
                employee.PersonnelNumber,
                names.GetValueOrDefault(employee.User),
                employee.Team,
                employee.Active))]);
    }
}
