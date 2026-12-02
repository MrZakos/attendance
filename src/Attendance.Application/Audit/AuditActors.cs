using System.Globalization;
using Attendance.Domain.Identity;

namespace Attendance.Application.Audit;

public static class AuditActors
{
    private const string UserPrefix = "user:";

    public static string User(UserId user) => string.Create(CultureInfo.InvariantCulture, $"{UserPrefix}{user.Value:N}");

    public static UserId? UserOf(string actor)
    {
        ArgumentNullException.ThrowIfNull(actor);

        return actor.StartsWith(UserPrefix, StringComparison.Ordinal) && Guid.TryParseExact(actor.AsSpan(UserPrefix.Length), "N", out var id)
            ? new UserId(id)
            : null;
    }

    public static string Operator(UserId user) => string.Create(CultureInfo.InvariantCulture, $"operator:{user.Value:N}");

    public static string System(string name) => string.Create(CultureInfo.InvariantCulture, $"system:{name}");

    public static string Company(TenantId company) => string.Create(CultureInfo.InvariantCulture, $"Company/{company.Value:N}");

    public static string Shift(ShiftId shift) => string.Create(CultureInfo.InvariantCulture, $"Shift/{shift.Value:N}");

    public static string Team(TeamId team) => string.Create(CultureInfo.InvariantCulture, $"Team/{team.Value:N}");

    public static string Employee(EmployeeId employee) => string.Create(CultureInfo.InvariantCulture, $"Employee/{employee.Value:N}");

    public static string Account(UserId user) => string.Create(CultureInfo.InvariantCulture, $"Account/{user.Value:N}");
}
