using Attendance.Application.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public sealed class EmployeeReader(IEmployeeRoster roster, IAccountDirectory accounts)
{
    public async Task<EmployeeView?> FindAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        await roster.FindAsync(company, employee, cancellationToken) is { } found
            ? (await ViewsAsync(company, [found], cancellationToken))[0]
            : null;

    public async Task<EmployeeView> RequireAsync(TenantId company, EmployeeId employee, CancellationToken cancellationToken) =>
        await FindAsync(company, employee, cancellationToken) ?? throw new InvalidOperationException("The employee disappeared during the change.");

    public async Task<IReadOnlyList<EmployeeView>> ViewsAsync(TenantId company, IReadOnlyList<EmployeeRecord> employees, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(employees);

        var facts = await accounts.DescribeAsync(company, [.. employees.Select(employee => employee.User)], cancellationToken);
        return [.. employees.Select(employee => EmployeeView.Of(employee, facts[employee.User]))];
    }
}
