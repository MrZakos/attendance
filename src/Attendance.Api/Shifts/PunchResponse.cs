using Attendance.Api.Clocking;
using Attendance.Domain.Shifts;

namespace Attendance.Api.Shifts;

public sealed record PunchResponse(ClockEventKind Kind, ClockTimeResponse At);
