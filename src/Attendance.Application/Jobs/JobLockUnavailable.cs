namespace Attendance.Application.Jobs;

public sealed record JobLockUnavailable(string Reason) : JobLockResult;
