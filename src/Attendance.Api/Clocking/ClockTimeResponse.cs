namespace Attendance.Api.Clocking;

public sealed record ClockTimeResponse(DateTimeOffset Local, DateTime Utc, string TimeZone, string Source, bool Verified);
