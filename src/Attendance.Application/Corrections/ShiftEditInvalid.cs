namespace Attendance.Application.Corrections;

public sealed record ShiftEditInvalid(string Field, string Code, string Title, IReadOnlyList<string> Offsets) : ShiftEditOutcome;
