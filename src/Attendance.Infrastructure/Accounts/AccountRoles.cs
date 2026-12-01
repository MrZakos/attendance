using Attendance.Application.Accounts;

namespace Attendance.Infrastructure.Accounts;

public static class AccountRoles
{
    public const string Employee = "Employee";
    public const string Manager = "Manager";
    public const string CompanyAdmin = "CompanyAdmin";
    public const string Operator = "Operator";

    public static readonly IReadOnlyDictionary<string, Guid> Ids = new Dictionary<string, Guid>(StringComparer.Ordinal)
    {
        [Employee] = new("6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a01"),
        [Manager] = new("6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a02"),
        [CompanyAdmin] = new("6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a03"),
        [Operator] = new("6f1c2c6e-2a4b-4f5e-9a51-0e7d3b9b1a04"),
    };

    public static readonly IReadOnlySet<string> RequiringMfa = new HashSet<string>(StringComparer.Ordinal) { Manager, CompanyAdmin, Operator };

    public static string NameOf(AccountRole role) => role switch
    {
        AccountRole.Employee => Employee,
        AccountRole.Manager => Manager,
        AccountRole.CompanyAdmin => CompanyAdmin,
        AccountRole.Operator => Operator,
        _ => throw new ArgumentOutOfRangeException(nameof(role), role, "Unknown account role."),
    };
}
