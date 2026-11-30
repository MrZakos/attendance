namespace Attendance.Domain.Time;

public sealed record ResolvedManualTime(DateTimeOffset Moment) : ManualTimeResolution;
