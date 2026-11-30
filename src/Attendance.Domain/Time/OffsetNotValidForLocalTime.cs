using NodaTime;

namespace Attendance.Domain.Time;

public sealed record OffsetNotValidForLocalTime(LocalDateTime LocalTime, Offset StatedOffset) : ManualTimeResolution;
