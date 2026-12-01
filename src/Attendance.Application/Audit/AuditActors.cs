using System.Globalization;
using Attendance.Domain.Identity;

namespace Attendance.Application.Audit;

public static class AuditActors
{
    public static string User(UserId user) => string.Create(CultureInfo.InvariantCulture, $"user:{user.Value:N}");

    public static string Operator(UserId user) => string.Create(CultureInfo.InvariantCulture, $"operator:{user.Value:N}");

    public static string System(string name) => string.Create(CultureInfo.InvariantCulture, $"system:{name}");

    public static string Company(TenantId company) => string.Create(CultureInfo.InvariantCulture, $"Company/{company.Value:N}");

    public static string Shift(ShiftId shift) => string.Create(CultureInfo.InvariantCulture, $"Shift/{shift.Value:N}");

    public static string Team(TeamId team) => string.Create(CultureInfo.InvariantCulture, $"Team/{team.Value:N}");

    public static string Employee(EmployeeId employee) => string.Create(CultureInfo.InvariantCulture, $"Employee/{employee.Value:N}");

    public static string Account(UserId user) => string.Create(CultureInfo.InvariantCulture, $"Account/{user.Value:N}");
}
