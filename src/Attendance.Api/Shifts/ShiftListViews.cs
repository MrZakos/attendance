using Attendance.Api.Clocking;
using Attendance.Application.Shifts;
using Attendance.Application.Shifts.GetPresence;
using Attendance.Application.Shifts.ListShifts;

namespace Attendance.Api.Shifts;

public static class ShiftListViews
{
    public static ShiftPageResponse Page(ShiftListPage page)
    {
        ArgumentNullException.ThrowIfNull(page);

        return new ShiftPageResponse([.. page.Items.Select(item => Item(item, page.TimeZoneId))], page.Next, page.TimeZoneId);
    }

    public static PresenceResponse Presence(PresenceListed listed)
    {
        ArgumentNullException.ThrowIfNull(listed);

        return new PresenceResponse([.. listed.People.Select(item => Item(item, listed.TimeZoneId))], listed.TimeZoneId);
    }

    private static ShiftListItemResponse Item(ShiftListItem item, string timeZone) =>
        new(
            item.Listed.Employee.Value,
            item.Listed.PersonnelNumber,
            item.DisplayName,
            item.Listed.Team?.Value,
            ClockViews.Shift(item.Listed.Shift, timeZone));
}
