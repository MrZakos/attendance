using System.ComponentModel;

namespace Attendance.Application.Clocking;

[ImmutableObject(true)]
public sealed record ClockSettings(string TimeZoneId, TimeSpan MissingClockOutLimit, bool CompanyActive);
