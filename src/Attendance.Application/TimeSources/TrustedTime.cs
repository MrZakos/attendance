using Attendance.Domain.Time;

namespace Attendance.Application.TimeSources;

public sealed record TrustedTime(ClockTime Time, TimeReading Evidence, TimeSpan ServerSkew) : TrustedClockResult;
