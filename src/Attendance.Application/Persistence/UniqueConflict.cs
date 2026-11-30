namespace Attendance.Application.Persistence;

public sealed record UniqueConflict(string IndexName) : CommitResult;
