using Attendance.Application.Clocking;
using Attendance.Application.Identity;
using Attendance.Application.Jobs;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Infrastructure.Persistence;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Logging;

namespace Attendance.Infrastructure.Jobs;

internal sealed partial class MissingClockOutSweep(
    TenantDbContextFactory contexts,
    IIdGenerator ids,
    JobMetrics metrics,
    ILogger<MissingClockOutSweep> logger) : IJob
{
    private readonly ILogger<MissingClockOutSweep> _logger = logger;
    private readonly CompanyCursor _companies = new(logger);

    public string Name => JobNames.MissingClockOutSweep;

    public TimeSpan Interval => TimeSpan.FromMinutes(5);

    public TimeSpan LockTime => TimeSpan.FromMinutes(4);

    public async Task RunAsync(CancellationToken cancellationToken) =>
        await _companies.ForEachAsync(await JobProcedures.CompaniesAsync(contexts, cancellationToken), SweepAsync, cancellationToken);

    private async Task SweepAsync(TenantId company, CancellationToken cancellationToken)
    {
        List<ShiftId> candidates;
        await using (var db = contexts.CreateFor(company))
        {
            var limit = await db.Tenants.Where(tenant => tenant.Id == company).Select(tenant => (TimeSpan?)tenant.Settings.MissingClockOutLimit).SingleOrDefaultAsync(cancellationToken);
            if (limit is null)
            {
                return;
            }

            var cutoff = await DatabaseClock.NowAsync(db, cancellationToken) - (limit.Value + ClockRules.Tolerance);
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
            await FlagAsync(company, candidate, cancellationToken);
        }
    }

    private async Task FlagAsync(TenantId company, ShiftId candidate, CancellationToken cancellationToken)
    {
        await using var db = contexts.CreateFor(company);
        if (await JobProcedures.FlagMissingClockOutAsync(db, company, candidate, ids.NewId(), cancellationToken) is not { } reason)
        {
            LogChangedMeanwhile(candidate.Value);
            return;
        }

        metrics.Flagged(reason);
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "Shift {Shift} changed while the sweep flagged it; the next run looks again")]
    private partial void LogChangedMeanwhile(Guid shift);
}
