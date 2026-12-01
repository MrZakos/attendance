using Attendance.Domain.Identity;

namespace Attendance.Infrastructure.Demo;

public static class DemoCredentials
{
    public const string CompanyName = "Demo AG";
    public const string CompanyCode = "demo";
    public const string TeamName = "Demo team";

    public static TenantId CompanyId { get; } = new(new Guid("44454d4f-0000-4000-8000-000000000001"));

    public static TeamId TeamId { get; } = new(new Guid("44454d4f-0000-4000-8000-000000000002"));

    public static DemoUser Operator { get; } = new("demo@platform", "Demo operator", "Platform-Tour-2026", "DEMOOPERATORDEMOOPERATORDEMOOPER", null);

    public static DemoUser Admin { get; } = new("admin@demo", "Demo admin", "Company-Tour-2026", "DEMOADMINDEMOADMINDEMOADMINDEMOA", null);

    public static DemoUser Manager { get; } = new("manager@demo", "Demo manager", "Team-Tour-2026", "DEMOMANAGERDEMOMANAGERDEMOMANAGE", "DEMO-001");

    public static DemoUser Employee { get; } = new("employee@demo", "Demo employee", "Staff-Tour-2026", null, "DEMO-002");

    public static IReadOnlyList<DemoUser> All { get; } = [Operator, Admin, Manager, Employee];
}
