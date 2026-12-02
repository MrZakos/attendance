using Microsoft.Extensions.Logging;

namespace Attendance.Application.Jobs;

public sealed partial class JobRunner(IJobLock locks, JobMetrics metrics, TimeProvider clock, ILogger<JobRunner> logger)
{
    public static readonly TimeSpan StopBeforeTheLockEnds = TimeSpan.FromSeconds(30);
    private readonly ILogger<JobRunner> _logger = logger;

    public async Task<string> RunOnceAsync(IJob job, CancellationToken stopping)
    {
        ArgumentNullException.ThrowIfNull(job);

        var outcome = await RunAsync(job, stopping);
        metrics.Ran(job.Name, outcome);
        return outcome;
    }

    private async Task<string> RunAsync(IJob job, CancellationToken stopping)
    {
        JobLockResult taken;
        try
        {
            taken = await locks.TryAcquireAsync(job.Name, job.LockTime, stopping);
        }
        catch (Exception exception) when (!stopping.IsCancellationRequested)
        {
            LogFailed(job.Name, exception);
            return JobOutcomes.Failed;
        }

        return taken switch
        {
            JobLockHeld => Held(job.Name),
            JobLockUnavailable unavailable => Unavailable(job.Name, unavailable.Reason),
            JobLockAcquired acquired => await RunHoldingTheLockAsync(job, acquired.Lease, stopping),
        };
    }

    private string Held(string job)
    {
        LogHeld(job);
        return JobOutcomes.LockHeld;
    }

    private string Unavailable(string job, string reason)
    {
        LogUnavailable(job, reason);
        return JobOutcomes.LockUnavailable;
    }

    private async Task<string> RunHoldingTheLockAsync(IJob job, IJobLease lease, CancellationToken stopping)
    {
        try
        {
            using var budget = new CancellationTokenSource(job.LockTime - StopBeforeTheLockEnds, clock);
            using var run = CancellationTokenSource.CreateLinkedTokenSource(stopping, budget.Token);
            try
            {
                await job.RunAsync(run.Token);
                return JobOutcomes.Completed;
            }
            catch (Exception exception) when (!stopping.IsCancellationRequested)
            {
                if (budget.IsCancellationRequested)
                {
                    LogTimedOut(job.Name);
                    return JobOutcomes.TimedOut;
                }

                LogFailed(job.Name, exception);
                return JobOutcomes.Failed;
            }
        }
        finally
        {
            await ReleaseAsync(job.Name, lease, stopping);
        }
    }

    private async Task ReleaseAsync(string job, IJobLease lease, CancellationToken stopping)
    {
        try
        {
            await lease.DisposeAsync();
        }
        catch (Exception exception) when (!stopping.IsCancellationRequested)
        {
            LogReleaseFailed(job, exception);
        }
    }

    [LoggerMessage(Level = LogLevel.Debug, Message = "Job {Job} skipped: another run holds its lock")]
    private partial void LogHeld(string job);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Job {Job} skipped: its lock store is unavailable ({Reason})")]
    private partial void LogUnavailable(string job, string reason);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Job {Job} stopped before its lock ran out; the next run continues")]
    private partial void LogTimedOut(string job);

    [LoggerMessage(Level = LogLevel.Error, Message = "Job {Job} failed")]
    private partial void LogFailed(string job, Exception exception);

    [LoggerMessage(Level = LogLevel.Warning, Message = "Job {Job} could not release its lock; the lock expires on its own")]
    private partial void LogReleaseFailed(string job, Exception exception);
}
