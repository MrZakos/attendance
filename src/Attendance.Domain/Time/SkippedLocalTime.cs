using NodaTime;

namespace Attendance.Domain.Time;

public sealed record SkippedLocalTime(LocalDateTime LocalTime) : ManualTimeResolution;
