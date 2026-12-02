namespace Attendance.Application.Shifts.GetPresence;

public sealed record PresenceListed(IReadOnlyList<ShiftListItem> People, string TimeZoneId) : PresenceResult;
