using Attendance.Application.Accounts;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;

namespace Attendance.Application.Employees;

public sealed record EmployeeView(
    EmployeeId Id,
    UserId User,
    string PersonnelNumber,
    string DisplayName,
    string SignInName,
    TeamId? Team,
    EmployeeStatus Status,
    bool Activated,
    string Version)
{
    public static EmployeeView Of(EmployeeRecord employee, AccountFacts account)
    {
        ArgumentNullException.ThrowIfNull(employee);
        ArgumentNullException.ThrowIfNull(account);

        return new(
            employee.Id,
            employee.User,
            employee.PersonnelNumber,
            account.DisplayName,
            account.SignInName,
            employee.Team,
            employee.Status,
            account.Activated,
            $"{employee.Version}.{account.Version}");
    }
}
