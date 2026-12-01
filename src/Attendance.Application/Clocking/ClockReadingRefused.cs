namespace Attendance.Application.Clocking;

public sealed record ClockReadingRefused(ClockOutcome Outcome) : ClockReading;
