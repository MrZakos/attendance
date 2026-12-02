using Attendance.Domain.Identity;

namespace Attendance.Application.Accounts;

public static class AccountNames
{
    public static async Task<IReadOnlyDictionary<UserId, string>> OfAsync(
        IAccountDirectory accounts,
        TenantId company,
        IEnumerable<UserId> users,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(users);

        var wanted = users.Distinct().ToList();
        return wanted.Count == 0
            ? new Dictionary<UserId, string>()
            : (await accounts.DescribeAsync(company, wanted, cancellationToken)).ToDictionary(pair => pair.Key, pair => pair.Value.DisplayName);
    }
}
