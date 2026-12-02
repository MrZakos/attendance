namespace Attendance.Application.Jobs;

public interface IJobLock
{
    Task<JobLockResult> TryAcquireAsync(string job, TimeSpan time, CancellationToken cancellationToken);
}
