using Attendance.Application.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Shifts;

public static class ShiftListItems
{
    public static async Task<IReadOnlyList<ShiftListItem>> NamedAsync(
        IAccountDirectory accounts,
        TenantId company,
        IReadOnlyList<ListedShift> shifts,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(accounts);
        ArgumentNullException.ThrowIfNull(shifts);

        var users = shifts.Select(shift => shift.User).Distinct().ToList();
        IReadOnlyDictionary<UserId, AccountFacts> names = users.Count == 0
            ? new Dictionary<UserId, AccountFacts>()
            : await accounts.DescribeAsync(company, users, cancellationToken);
        return [.. shifts.Select(shift => new ShiftListItem(shift, names.TryGetValue(shift.User, out var facts) ? facts.DisplayName : null))];
    }
}
