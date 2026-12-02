using NodaTime;

namespace Attendance.Application.Corrections;

public sealed record ManualTime(LocalDateTime Local, Offset? Offset);
