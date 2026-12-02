using Attendance.Application.Idempotency;

namespace Attendance.Application.Corrections;

public sealed record ShiftEditAnswered(IdempotencyResponse Answer) : ShiftEditOutcome;
