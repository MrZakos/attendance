using System.Text.Json;
using Attendance.Application.Audit;
using Attendance.Application.Clocking;
using Attendance.Application.Identity;
using Attendance.Application.Jobs;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Infrastructure.Audit;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Attendance.Infrastructure.Jobs;

internal sealed partial class MissingClockOutSweep(
    TenantDbContextFactory contexts,
    IIdGenerator ids,
    TimeProvider clock,
    JobMetrics metrics,
    ILogger<MissingClockOutSweep> logger) : IJob
{
    private readonly ILogger<MissingClockOutSweep> _logger = logger;
    private int _runs;

    public string Name => JobNames.MissingClockOutSweep;

    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public TimeSpan LockTime => TimeSpan.FromMinutes(4);

    public async Task RunAsync(CancellationToken cancellationToken) =>
        await CompanyRuns.ForEachAsync(
            await JobCompanies.ListAsync(contexts, cancellationToken),
            Interlocked.Increment(ref _runs),
            SweepAsync,
            _logger,
            cancellationToken);

    private async Task SweepAsync(TenantId company, CancellationToken cancellationToken)
    {
        TimeSpan grace;
        List<ShiftId> candidates;
        await using (var db = contexts.CreateFor(company))
        {
            var limit = await db.Tenants.Where(tenant => tenant.Id == company).Select(tenant => (TimeSpan?)tenant.Settings.MissingClockOutLimit).SingleOrDefaultAsync(cancellationToken);
            if (limit is null)
            {
                return;
            }

            grace = limit.Value + ClockRules.Tolerance;
            var cutoff = await DatabaseClock.NowAsync(db, cancellationToken) - grace;
            candidates = await (
                    from shift in db.Shifts
                    join employee in db.Employees on new { shift.TenantId, shift.EmployeeId } equals new { employee.TenantId, EmployeeId = employee.Id }
                    where shift.TenantId == company
                        && shift.Status == ShiftStatus.Open
                        && (shift.Start.Moment < cutoff || employee.Status == EmployeeStatus.Inactive)
                    select shift.Id)
                .ToListAsync(cancellationToken);
        }

        foreach (var candidate in candidates)
        {
            await FlagAsync(company, candidate, grace, cancellationToken);
        }
    }

    private async Task FlagAsync(TenantId company, ShiftId candidate, TimeSpan grace, CancellationToken cancellationToken)
    {
        await using var db = contexts.CreateFor(company);
        var shift = await db.Shifts.SingleOrDefaultAsync(saved => saved.TenantId == company && saved.Id == candidate, cancellationToken);
        if (shift is null)
        {
            return;
        }

        var now = await DatabaseClock.NowAsync(db, cancellationToken);
        var inactive = await db.Employees.AnyAsync(
            employee => employee.TenantId == company && employee.Id == shift.EmployeeId && employee.Status == EmployeeStatus.Inactive,
            cancellationToken);
        var reason = inactive ? SweepReasons.EmployeeInactive : SweepReasons.MissingClockOut;
        if (!(inactive ? shift.FlagMissingClockOut() : shift.FlagIfOpenLongerThan(grace, now)))
        {
            return;
        }

        db.AuditEvents.Add(AuditRecords.Company(
            company,
            new AuditEntry(
                AuditActors.System(JobNames.MissingClockOutSweep),
                "shift.flagged",
                AuditActors.Shift(shift.Id),
                JsonSerializer.Serialize(new { Reason = reason, FlaggedAt = now, AttendanceTime = false })),
            ids,
            clock));
        try
        {
            await db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            LogChangedMeanwhile(shift.Id.Value);
            return;
        }

        metrics.Flagged(reason);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Shift {Shift} changed while the sweep flagged it; the next run looks again")]
    private partial void LogChangedMeanwhile(Guid shift);
}
