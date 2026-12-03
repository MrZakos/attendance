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

        var names = await AccountNames.OfAsync(accounts, company, shifts.Select(shift => shift.User), cancellationToken);
        return [.. shifts.Select(shift => new ShiftListItem(shift, names.GetValueOrDefault(shift.User)))];
    }
}
