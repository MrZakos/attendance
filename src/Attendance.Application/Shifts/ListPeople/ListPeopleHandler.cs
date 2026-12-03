using Attendance.Application.Accounts;
using Attendance.Application.Messaging;
using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts.ListPeople;

public sealed class ListPeopleHandler(IShiftViews views, IAccountDirectory accounts) : IQueryHandler<ListPeopleQuery, PeopleListed>
{
    public async Task<PeopleListed> HandleAsync(ListPeopleQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var reach = await views.ReachAsync(query.Company, new ShiftAudience(query.Actor, query.ActsAsAdmin), cancellationToken);
        var users = reach.Employees.Select(employee => employee.User).Distinct().ToList();
        IReadOnlyDictionary<UserId, AccountFacts> names = users.Count == 0
            ? new Dictionary<UserId, AccountFacts>()
            : await accounts.DescribeAsync(query.Company, users, cancellationToken);
        return new PeopleListed(
            reach.Teams,
            [.. reach.Employees.Select(employee => new ReachablePerson(
                employee.Employee,
                employee.PersonnelNumber,
                names.TryGetValue(employee.User, out var facts) ? facts.DisplayName : null,
                employee.Team,
                employee.Active))]);
    }
}
