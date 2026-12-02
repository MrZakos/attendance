using System.Diagnostics.Metrics;
using System.Globalization;
using Aspire.Hosting.ApplicationModel;
using Attendance.Application.Clocking;
using Attendance.Application.Jobs;
using Attendance.Domain.Shifts;
using Attendance.Domain.Tenants;
using Microsoft.Data.SqlClient;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Diagnostics.Metrics.Testing;
using StackExchange.Redis;

namespace Attendance.EndToEnd.Tests;

[Collection(SerialJobs.Name)]
public sealed class JobTests(AppHostFixture fixture)
{
    private const string Redis = "redis";
    private const int ExpiredKeys = IdempotencyCleanupBatches * 500 + 100;
    private const int IdempotencyCleanupBatches = 1;

    [Fact]
    public async Task TheSweepFlagsEachOverdueShiftOnceAndNeverEarly()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var (kitchen, _) = await Teams.CreateAsync(company, "Kitchen", cancellationToken);
        var anna = (await Crew.HireAsync(company, "anna", kitchen, cancellationToken)).EmployeeId;
        var ben = (await Crew.HireAsync(company, "ben", kitchen, cancellationToken)).EmployeeId;
        var cara = (await Crew.HireAsync(company, "cara", kitchen, cancellationToken)).EmployeeId;
        var grace = TenantSettings.Default.MissingClockOutLimit + ClockRules.Tolerance;
        var now = DateTimeOffset.UtcNow;
        var overdue = Crew.Open(company, anna, Iso(now - grace - TimeSpan.FromMinutes(1)));
        var raced = Crew.Open(company, ben, Iso(now.AddMinutes(-5)));
        var notYet = Crew.Open(company, cara, Iso(now - grace + TimeSpan.FromMinutes(1)));
        await Crew.InsertAsync(fixture, company, [overdue, raced, notYet], cancellationToken);
        await fixture.ExecuteAsync(
            "UPDATE [dbo].[Employees] SET [Status] = 1 WHERE [TenantId] = @company AND [Id] = @employee;",
            cancellationToken,
            new SqlParameter("@company", company.Id.Value),
            new SqlParameter("@employee", ben));
        await using var services = await Jobs.ServicesAsync(fixture, TimeProvider.System, cancellationToken);
        var runner = services.GetRequiredService<JobRunner>();
        var sweep = services.Named(JobNames.MissingClockOutSweep);
        using var flagged = new MetricCollector<long>(services.GetRequiredService<IMeterFactory>(), JobMetrics.MeterName, JobMetrics.FlaggedInstrument);

        (await runner.RunOnceAsync(sweep, cancellationToken)).ShouldBe(JobOutcomes.Completed);
        (await runner.RunOnceAsync(sweep, cancellationToken)).ShouldBe(JobOutcomes.Completed);

        (await StateAsync(overdue.Id.Value, cancellationToken)).ShouldBe((ShiftStatus.MissingClockOut, 1));
        (await StateAsync(raced.Id.Value, cancellationToken)).ShouldBe((ShiftStatus.MissingClockOut, 1));
        (await StateAsync(notYet.Id.Value, cancellationToken)).ShouldBe((ShiftStatus.Open, 0));
        var audits = await fixture.QueryAsync(
            """
            SELECT [Entity], JSON_VALUE([Data], '$.Reason'), JSON_VALUE([Data], '$.AttendanceTime') FROM [dbo].[AuditEvents]
            WHERE [TenantId] = @company AND [Action] = 'shift.flagged' AND [Actor] = 'system:missing-clock-out-sweep';
            """,
            cancellationToken,
            new SqlParameter("@company", company.Id.Value));
        audits.Select(row => $"{row[0]} {row[1]} {row[2]}").Order(StringComparer.Ordinal).ShouldBe(
            new[]
            {
                $"Shift/{overdue.Id.Value:N} {SweepReasons.MissingClockOut} false",
                $"Shift/{raced.Id.Value:N} {SweepReasons.EmployeeInactive} false",
            }.Order(StringComparer.Ordinal));
        var reasons = flagged.GetMeasurementSnapshot().Select(measurement => (string)measurement.Tags[JobMetrics.ReasonTag]!).ToList();
        reasons.ShouldContain(reason => reason == SweepReasons.MissingClockOut);
        reasons.ShouldContain(reason => reason == SweepReasons.EmployeeInactive);
    }

    [Fact]
    public async Task ARunIsSkippedWhileAnotherHoldsTheLockOrRedisIsStopped()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = await Jobs.ServicesAsync(fixture, TimeProvider.System, cancellationToken);
        var runner = services.GetRequiredService<JobRunner>();
        var cleanup = services.Named(JobNames.IdempotencyCleanup);
        var redis = services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var key = new RedisKey(Jobs.LockKeyPrefix + JobNames.IdempotencyCleanup);

        await redis.StringSetAsync(key, "another-run", TimeSpan.FromMinutes(1));
        (await runner.RunOnceAsync(cleanup, cancellationToken)).ShouldBe(JobOutcomes.LockHeld);
        ((string?)await redis.StringGetAsync(key)).ShouldBe("another-run");
        await redis.KeyDeleteAsync(key);
        (await runner.RunOnceAsync(cleanup, cancellationToken)).ShouldBe(JobOutcomes.Completed);
        (await redis.KeyExistsAsync(key)).ShouldBeFalse();

        var commands = fixture.Application.Services.GetRequiredService<ResourceCommandService>();
        var notifications = fixture.Application.Services.GetRequiredService<ResourceNotificationService>();
        var stopped = await commands.ExecuteCommandAsync(Redis, KnownResourceCommands.StopCommand, cancellationToken);
        stopped.Success.ShouldBeTrue(stopped.Message);
        try
        {
            await notifications.WaitForResourceAsync(Redis, KnownResourceStates.TerminalStates, cancellationToken);
            (await runner.RunOnceAsync(cleanup, cancellationToken)).ShouldBe(JobOutcomes.LockUnavailable);
        }
        finally
        {
            using var restart = new CancellationTokenSource(TimeSpan.FromMinutes(2));
            var started = await commands.ExecuteCommandAsync(Redis, KnownResourceCommands.StartCommand, restart.Token);
            started.Success.ShouldBeTrue(started.Message);
            await notifications.WaitForResourceHealthyAsync(Redis, restart.Token);
        }

        var deadline = DateTimeOffset.UtcNow + TimeSpan.FromMinutes(1);
        var outcome = await runner.RunOnceAsync(cleanup, cancellationToken);
        while (!string.Equals(outcome, JobOutcomes.Completed, StringComparison.Ordinal) && DateTimeOffset.UtcNow < deadline)
        {
            await Task.Delay(TimeSpan.FromSeconds(1), cancellationToken);
            outcome = await runner.RunOnceAsync(cleanup, cancellationToken);
        }

        outcome.ShouldBe(JobOutcomes.Completed);
    }

    [Fact]
    public async Task TheLockExpiresOnItsOwnAndReleasesOnlyItsOwnKey()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var services = await Jobs.ServicesAsync(fixture, TimeProvider.System, cancellationToken);
        var locks = services.GetRequiredService<IJobLock>();
        var redis = services.GetRequiredService<IConnectionMultiplexer>().GetDatabase();
        var job = $"probe-{Guid.NewGuid():N}";
        var key = new RedisKey(Jobs.LockKeyPrefix + job);

        var acquired = (await locks.TryAcquireAsync(job, TimeSpan.FromMinutes(1), cancellationToken)).ShouldBeOfType<JobLockAcquired>();
        await using (acquired.Lease)
        {
            var expiry = await redis.KeyTimeToLiveAsync(key);
            expiry.ShouldNotBeNull();
            expiry.Value.ShouldBeInRange(TimeSpan.FromSeconds(1), TimeSpan.FromMinutes(1));
            (await locks.TryAcquireAsync(job, TimeSpan.FromMinutes(1), cancellationToken)).ShouldBeOfType<JobLockHeld>();
            await redis.StringSetAsync(key, "the-next-holder", TimeSpan.FromMinutes(1));
        }

        ((string?)await redis.StringGetAsync(key)).ShouldBe("the-next-holder");
        await redis.KeyDeleteAsync(key);
    }

    [Fact]
    public async Task TheCleanupRemovesExpiredKeysInBatchesAndKeepsLiveOnes()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var company = await People.CompanyWithAdminAsync(fixture, cancellationToken);
        var user = Guid.NewGuid();
        var live = Guid.NewGuid();
        await fixture.ExecuteAsync(
            """
            INSERT INTO [dbo].[IdempotencyKeys] ([TenantId], [UserId], [Key], [RequestHash], [ClaimToken], [ClaimedAtUtc], [Status], [ExpiresAtUtc])
            SELECT TOP (@expired) @company, @user, NEWID(), REPLICATE('a', 64), NEWID(), DATEADD(hour, -25, SYSUTCDATETIME()), 0, DATEADD(hour, -1, SYSUTCDATETIME())
            FROM sys.all_objects a CROSS JOIN sys.all_objects b;
            INSERT INTO [dbo].[IdempotencyKeys] ([TenantId], [UserId], [Key], [RequestHash], [ClaimToken], [ClaimedAtUtc], [Status], [ExpiresAtUtc])
            VALUES (@company, @user, @live, REPLICATE('b', 64), NEWID(), SYSUTCDATETIME(), 0, DATEADD(hour, 23, SYSUTCDATETIME()));
            """,
            cancellationToken,
            new SqlParameter("@expired", ExpiredKeys),
            new SqlParameter("@company", company.Id.Value),
            new SqlParameter("@user", user),
            new SqlParameter("@live", live));
        await using var services = await Jobs.ServicesAsync(fixture, TimeProvider.System, cancellationToken);

        (await services.GetRequiredService<JobRunner>().RunOnceAsync(services.Named(JobNames.IdempotencyCleanup), cancellationToken)).ShouldBe(JobOutcomes.Completed);

        var left = await fixture.QueryAsync(
            "SELECT [Key] FROM [dbo].[IdempotencyKeys] WHERE [TenantId] = @company AND [UserId] = @user;",
            cancellationToken,
            new SqlParameter("@company", company.Id.Value),
            new SqlParameter("@user", user));
        left.Select(row => (Guid)row[0]).ShouldBe([live]);
    }

    private static string Iso(DateTimeOffset moment) => moment.ToString("o", CultureInfo.InvariantCulture);

    private async Task<(ShiftStatus Status, int Revision)> StateAsync(Guid shift, CancellationToken cancellationToken)
    {
        var row = (await fixture.QueryAsync(
            "SELECT [Status], [Revision] FROM [dbo].[Shifts] WHERE [Id] = @shift;",
            cancellationToken,
            new SqlParameter("@shift", shift))).ShouldHaveSingleItem();
        return ((ShiftStatus)Convert.ToInt32(row[0], CultureInfo.InvariantCulture), Convert.ToInt32(row[1], CultureInfo.InvariantCulture));
    }
}
