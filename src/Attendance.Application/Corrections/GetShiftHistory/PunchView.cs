using Attendance.Domain.Shifts;

namespace Attendance.Application.Corrections.GetShiftHistory;

public sealed record PunchView(ClockEventKind Kind, DateTimeOffset At, string Provider);
