namespace Attendance.Application.Shifts.ListShifts;

public sealed record ShiftListPage(IReadOnlyList<ShiftListItem> Items, string? Next, string TimeZoneId);
