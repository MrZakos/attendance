using System.Globalization;
using Attendance.Application.Jobs;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Time.Testing;

namespace Attendance.Application.Tests;

public sealed class JobRunnerTests : IDisposable
{
    private readonly FakeTimeProvider _clock = new(DateTimeOffset.Parse("2026-12-02T10:00:00Z", CultureInfo.InvariantCulture));
    private readonly FakeJobLock _locks = new();
    private readonly TestMeterFactory _meters = new();
    private readonly JobMetrics _metrics;
    private readonly MetricCollector<long> _runs;
    private readonly JobRunner _runner;

    public JobRunnerTests()
    {
        _metrics = new JobMetrics(_meters);
        _runs = new MetricCollector<long>(_meters, JobMetrics.MeterName, JobMetrics.RunsInstrument);
        _runner = new JobRunner(_locks, _metrics, _clock, NullLogger<JobRunner>.Instance);
    }

    [Fact]
    public async Task AJobThatFinishesCompletesUnderItsLockAndReleasesIt()
    {
        var job = new FakeJob(_ => Task.CompletedTask);

        (await _runner.RunOnceAsync(job, CancellationToken.None)).ShouldBe(JobOutcomes.Completed);

        _locks.Requested.ShouldBe([(job.Name, job.LockTime)]);
        _locks.Released.ShouldBe(1);
        Runs().ShouldBe([(job.Name, JobOutcomes.Completed, 1L)]);
    }

    [Fact]
    public async Task AHeldOrUnavailableLockSkipsTheRunWithoutRunningTheJob()
    {
        var ran = 0;
        var job = new FakeJob(_ =>
        {
            ran++;
            return Task.CompletedTask;
        });

        _locks.Next = new JobLockHeld();
        (await _runner.RunOnceAsync(job, CancellationToken.None)).ShouldBe(JobOutcomes.LockHeld);
        _locks.Next = new JobLockUnavailable("RedisConnectionException");
        (await _runner.RunOnceAsync(job, CancellationToken.None)).ShouldBe(JobOutcomes.LockUnavailable);

        ran.ShouldBe(0);
        Runs().ShouldBe([(job.Name, JobOutcomes.LockHeld, 1L), (job.Name, JobOutcomes.LockUnavailable, 1L)]);
    }

    [Fact]
    public async Task AJobThatThrowsFailsAndStillReleasesItsLock()
    {
        var job = new FakeJob(_ => throw new InvalidOperationException("The database went away."));

        (await _runner.RunOnceAsync(job, CancellationToken.None)).ShouldBe(JobOutcomes.Failed);

        _locks.Released.ShouldBe(1);
        Runs().ShouldBe([(job.Name, JobOutcomes.Failed, 1L)]);
    }

    [Fact]
    public async Task ALockStoreThatThrowsSomethingUnexpectedFailsTheRun()
    {
        _locks.Failure = new InvalidOperationException("Unexpected.");

        (await _runner.RunOnceAsync(new FakeJob(_ => Task.CompletedTask), CancellationToken.None)).ShouldBe(JobOutcomes.Failed);
    }

    [Fact]
    public async Task ARunStopsBeforeItsLockRunsOut()
    {
        var job = new FakeJob(token => Task.Delay(Timeout.InfiniteTimeSpan, token));

        var running = _runner.RunOnceAsync(job, CancellationToken.None);
        _clock.Advance(job.LockTime - JobRunner.StopBeforeTheLockEnds - TimeSpan.FromSeconds(1));
        running.IsCompleted.ShouldBeFalse();
        _clock.Advance(TimeSpan.FromSeconds(1));

        (await running).ShouldBe(JobOutcomes.TimedOut);
        _locks.Released.ShouldBe(1);
        Runs().ShouldBe([(job.Name, JobOutcomes.TimedOut, 1L)]);
    }

    [Fact]
    public async Task ABudgetThatRunsOutInsideAnyCallIsATimeout()
    {
        var job = new FakeJob(async token =>
        {
            try
            {
                await Task.Delay(Timeout.InfiniteTimeSpan, token);
            }
            catch (OperationCanceledException cancelled)
            {
                throw new InvalidOperationException("Operation cancelled by user.", cancelled);
            }
        });

        var running = _runner.RunOnceAsync(job, CancellationToken.None);
        _clock.Advance(job.LockTime);

        (await running).ShouldBe(JobOutcomes.TimedOut);
    }

    [Fact]
    public async Task ACancellationFromNeitherTokenIsAFailure() =>
        (await _runner.RunOnceAsync(new FakeJob(_ => throw new OperationCanceledException()), CancellationToken.None)).ShouldBe(JobOutcomes.Failed);

    [Fact]
    public async Task AReleaseThatThrowsStillEndsTheRunWithItsOutcome()
    {
        _locks.ReleaseFailure = new InvalidOperationException("The lock store went away.");

        (await _runner.RunOnceAsync(new FakeJob(_ => Task.CompletedTask), CancellationToken.None)).ShouldBe(JobOutcomes.Completed);

        _locks.Released.ShouldBe(1);
    }

    [Fact]
    public async Task AReleaseCancelledByTheLockStoreStillEndsTheRunWithItsOutcome()
    {
        _locks.ReleaseFailure = new OperationCanceledException();

        (await _runner.RunOnceAsync(new FakeJob(_ => Task.CompletedTask), CancellationToken.None)).ShouldBe(JobOutcomes.Completed);
    }

    [Fact]
    public async Task StoppingTheWorkerEndsTheRunWithoutAnOutcome()
    {
        using var stopping = new CancellationTokenSource();
        var running = _runner.RunOnceAsync(new FakeJob(token => Task.Delay(Timeout.InfiniteTimeSpan, token)), stopping.Token);

        await stopping.CancelAsync();

        await Should.ThrowAsync<TaskCanceledException>(running);
        _locks.Released.ShouldBe(1);
        Runs().ShouldBeEmpty();
    }

    [Fact]
    public void StartingReportsEveryOutcomeAndEveryReasonAtZero()
    {
        using var flagged = new MetricCollector<long>(_meters, JobMetrics.MeterName, JobMetrics.FlaggedInstrument);

        _metrics.Start([JobNames.MissingClockOutSweep, JobNames.IdempotencyCleanup]);

        Runs().Count.ShouldBe(2 * JobOutcomes.All.Count);
        Runs().ShouldAllBe(run => run.Value == 0);
        Runs().Select(run => run.Outcome).Distinct(StringComparer.Ordinal).ShouldBe(JobOutcomes.All, ignoreOrder: true);
        flagged.GetMeasurementSnapshot().Select(measurement => (string)measurement.Tags[JobMetrics.ReasonTag]!).ShouldBe(SweepReasons.All);
        flagged.GetMeasurementSnapshot().ShouldAllBe(measurement => measurement.Value == 0);
    }

    public void Dispose()
    {
        _runs.Dispose();
        _meters.Dispose();
    }

    private List<(string Job, string Outcome, long Value)> Runs() =>
        [.. _runs.GetMeasurementSnapshot().Select(measurement => ((string)measurement.Tags[JobMetrics.JobTag]!, (string)measurement.Tags[JobMetrics.OutcomeTag]!, measurement.Value))];
}
