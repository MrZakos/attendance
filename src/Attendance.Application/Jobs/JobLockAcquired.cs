namespace Attendance.Application.Jobs;

public sealed record JobLockAcquired(IJobLease Lease) : JobLockResult;
