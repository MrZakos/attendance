namespace Attendance.Application.Corrections;

public sealed record ShiftEditRejected(int Status, string Code, string Title) : ShiftEditOutcome;
