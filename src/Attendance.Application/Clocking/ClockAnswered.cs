using Attendance.Application.Idempotency;

namespace Attendance.Application.Clocking;

public sealed record ClockAnswered(IdempotencyResponse Answer) : ClockOutcome;
