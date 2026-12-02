using Attendance.Application.Jobs;

namespace Attendance.Application.Tests;

internal sealed class FakeJobLock : IJobLock
{
    public JobLockResult? Next { get; set; }

    public Exception? Failure { get; set; }

    public Exception? ReleaseFailure { get; set; }

    public List<(string Job, TimeSpan Time)> Requested { get; } = [];

    public int Released { get; private set; }

    public Task<JobLockResult> TryAcquireAsync(string job, TimeSpan time, CancellationToken cancellationToken)
    {
        Requested.Add((job, time));
        return Failure is { } failure
            ? Task.FromException<JobLockResult>(failure)
            : Task.FromResult(Next ?? new JobLockAcquired(new Lease(this)));
    }

    private sealed class Lease(FakeJobLock owner) : IJobLease
    {
        public ValueTask DisposeAsync()
        {
            owner.Released++;
            return owner.ReleaseFailure is { } failure ? ValueTask.FromException(failure) : ValueTask.CompletedTask;
        }
    }
}
