using NodaTime;

namespace Attendance.Domain.Time;

public sealed record AmbiguousLocalTime(LocalDateTime LocalTime, Offset EarlierOffset, Offset LaterOffset) : ManualTimeResolution;
