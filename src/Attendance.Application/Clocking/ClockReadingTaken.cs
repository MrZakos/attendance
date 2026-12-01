using Attendance.Application.TimeSources;

namespace Attendance.Application.Clocking;

public sealed record ClockReadingTaken(TrustedTime Time, ClockSettings Settings) : ClockReading;
