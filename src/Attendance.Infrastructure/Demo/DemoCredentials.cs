using Attendance.Application.Accounts;
using Attendance.Domain.Identity;
using Attendance.Infrastructure.Accounts;

namespace Attendance.Infrastructure.Demo;

public static class DemoCredentials
{
    public const string CompanyName = "Demo AG";
    public const string CompanyCode = "demo";
    public const string TeamName = "Demo team";

    public static TenantId CompanyId { get; } = new(new Guid("44454d4f-0000-4000-8000-000000000001"));

    public static TeamId TeamId { get; } = new(new Guid("44454d4f-0000-4000-8000-000000000002"));

    public static DemoUser Operator { get; } = new("demo@platform", "Demo operator", "Platform-Tour-2026", AccountRole.Operator, null);

    public static DemoUser Admin { get; } = new("admin@demo", "Demo admin", "Company-Tour-2026", AccountRole.CompanyAdmin, null);

    public static DemoUser Manager { get; } = new("manager@demo", "Demo manager", "Team-Tour-2026", AccountRole.Manager, "DEMO-001");

    public static DemoUser Employee { get; } = new("employee@demo", "Demo employee", "Staff-Tour-2026", AccountRole.Employee, "DEMO-002");

    public static IReadOnlyList<DemoUser> All { get; } = [Operator, Admin, Manager, Employee];

    public static bool IsDemoAccount(AttendanceUser user)
    {
        ArgumentNullException.ThrowIfNull(user);

        return user.TenantId is { } company
            ? company == CompanyId.Value && All.Any(person => person != Operator && string.Equals(person.SignInName, user.UserName, StringComparison.Ordinal))
            : string.Equals(Operator.SignInName, user.UserName, StringComparison.Ordinal);
    }
}
