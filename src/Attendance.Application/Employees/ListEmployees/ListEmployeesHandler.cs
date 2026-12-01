using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Messaging;
using Attendance.Application.Teams;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees.ListEmployees;

public sealed class ListEmployeesHandler(IEmployeeRoster roster, EmployeeReader reader, ITeamDirectory teams)
    : IQueryHandler<ListEmployeesQuery, ListEmployeesResult>
{
    public const int DefaultLimit = 50;
    public const int MostPerPage = 200;

    public async Task<ListEmployeesResult> HandleAsync(ListEmployeesQuery query, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(query);

        var limit = query.Limit ?? DefaultLimit;
        if (limit is < 1 or > MostPerPage)
        {
            return new EmployeeListRejected("limit");
        }

        if (query.Status is { } status && !Enum.IsDefined(status))
        {
            return new EmployeeListRejected("status");
        }

        if (query.After is { Length: 0 or > AddEmployeeHandler.LongestPersonnelNumber })
        {
            return new EmployeeListRejected("after");
        }

        TeamId? team = null;
        if (query.TeamId is { } id)
        {
            if (id == Guid.Empty || !await teams.ExistsAsync(query.Company, new TeamId(id), cancellationToken))
            {
                return new EmployeeListTeamMissing();
            }

            team = new TeamId(id);
        }

        var found = await roster.ListAsync(query.Company, new EmployeeListFilter(team, query.Status, query.After, limit + 1), cancellationToken);
        var page = found.Take(limit).ToList();
        var next = found.Count > limit ? page[^1].PersonnelNumber : null;
        return new EmployeesListed(new EmployeePage(await reader.ViewsAsync(query.Company, page, cancellationToken), next));
    }
}
