using Attendance.Application.Jobs;
using Microsoft.Extensions.Options;

namespace Attendance.Worker;

internal sealed partial class JobScheduler(
    IEnumerable<IJob> jobs,
    JobRunner runner,
    JobMetrics metrics,
    IOptions<JobOptions> options,
    TimeProvider clock,
    ILogger<JobScheduler> logger) : BackgroundService
{
    private readonly ILogger<JobScheduler> _logger = logger;

    protected override Task ExecuteAsync(CancellationToken stoppingToken)
    {
        var scheduled = jobs.ToList();
        metrics.Start(scheduled.Select(job => job.Name));
        if (!options.Value.Enabled)
        {
            LogJobsOff();
            return Task.CompletedTask;
        }

        return Task.WhenAll(scheduled.Select(job => LoopAsync(job, stoppingToken)));
    }

    private async Task LoopAsync(IJob job, CancellationToken stoppingToken)
    {
        while (!stoppingToken.IsCancellationRequested)
        {
            try
            {
                await runner.RunOnceAsync(job, stoppingToken);
            }
            catch (Exception exception) when (!stoppingToken.IsCancellationRequested)
            {
                LogRunEscaped(job.Name, exception);
            }

            await Task.Delay(job.Interval, clock, stoppingToken);
        }
    }

    [LoggerMessage(Level = LogLevel.Error, Message = "A run of job {Job} ended with an error the runner did not handle; the schedule goes on")]
    private partial void LogRunEscaped(string job, Exception exception);

    [LoggerMessage(Level = LogLevel.Information, Message = "Jobs are off; the worker only reports its metrics")]
    private partial void LogJobsOff();
}
