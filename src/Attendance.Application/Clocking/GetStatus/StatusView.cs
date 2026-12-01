namespace Attendance.Application.Clocking.GetStatus;

public sealed record StatusView(ShiftView? OpenShift, IReadOnlyList<ShiftView> FlaggedShifts, string TimeZoneId) : StatusResult;
