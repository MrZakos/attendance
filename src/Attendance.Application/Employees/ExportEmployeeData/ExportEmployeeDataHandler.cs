using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Clocking;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Messaging;
using Attendance.Application.Shifts;
using Attendance.Application.Teams;
using Attendance.Domain.Identity;
using NodaTime;

namespace Attendance.Application.Employees.ExportEmployeeData;

public sealed class ExportEmployeeDataHandler(
    EmployeeReader employees,
    IAccountDirectory accounts,
    ITeamDirectory teams,
    IAttendanceReads attendance,
    IEmployeeDataReads reads,
    IClockSettings settings,
    IAuditLog audit,
    TimeProvider time) : ICommandHandler<ExportEmployeeDataCommand, EmployeeDataExportResult>
{
    public const string Action = "employee.data-exported";
    public const string Self = "self";

    public async Task<EmployeeDataExportResult> HandleAsync(ExportEmployeeDataCommand command, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        if (await employees.FindAsync(command.Company, command.Employee, cancellationToken) is not { } employee)
        {
            return new EmployeeDataExportNotFound();
        }

        var zone = await CompanyZones.OfAsync(settings, command.Company, cancellationToken);
        var account = await accounts.ExportAsync(command.Company, employee.User, cancellationToken);
        var companyTeams = await teams.ListAsync(command.Company, cancellationToken);
        var shifts = await ShiftsAsync(command.Company, employee, zone, cancellationToken);
        var events = await AuditEventsAsync(command.Company, employee, shifts, cancellationToken);
        await audit.WriteAsync(
            command.Company,
            EmployeeAudit.Entry(command.Admin, Action, employee.Id, new { Shifts = shifts.Count, AuditEvents = events.Count }),
            cancellationToken);
        var exportedAt = time.GetUtcNow();
        return new EmployeeDataExported(new EmployeeDataExport(
            exportedAt,
            Instant.FromDateTimeOffset(exportedAt).InZone(DateTimeZoneProviders.Tzdb[zone]).Date.ToDateOnly(),
            zone,
            employee,
            companyTeams.FirstOrDefault(team => team.Id == employee.Team),
            [.. companyTeams.Where(team => team.Managers.Contains(employee.Id))],
            account,
            shifts,
            events));
    }

    private async Task<IReadOnlyList<ShiftHistoryView>> ShiftsAsync(TenantId company, EmployeeView employee, string zone, CancellationToken cancellationToken)
    {
        var shifts = (await attendance.ShiftsAsync(company, employee.Id, DateOnly.MinValue, DateOnly.MaxValue, cancellationToken))
            .OrderBy(shift => shift.Start.Moment)
            .ThenBy(shift => shift.Id);
        var punches = (await reads.PunchesAsync(company, employee.Id, cancellationToken)).ToLookup(punch => punch.Shift, punch => punch.Punch);
        var corrections = await reads.CorrectionsAsync(company, employee.Id, cancellationToken);
        var named = await CorrectorNames.NamedAsync(accounts, company, [.. corrections.Select(correction => correction.Correction)], cancellationToken);
        var changes = corrections.Zip(named, (correction, view) => (correction.Shift, View: view)).ToLookup(change => change.Shift, change => change.View);
        return [.. shifts.Select(shift => new ShiftHistoryView(shift, zone, [.. punches[shift.Id]], [.. changes[shift.Id]]))];
    }

    private async Task<IReadOnlyList<ExportedAuditEvent>> AuditEventsAsync(
        TenantId company,
        EmployeeView employee,
        IReadOnlyList<ShiftHistoryView> shifts,
        CancellationToken cancellationToken)
    {
        var self = AuditActors.User(employee.User);
        var own = new HashSet<string>(StringComparer.Ordinal) { AuditActors.Employee(employee.Id), AuditActors.Account(employee.User) };
        own.UnionWith(shifts.Select(shift => AuditActors.Shift(shift.Shift.Id)));
        var entries = await reads.AuditEventsAsync(company, self, own, cancellationToken);
        var names = await AccountNames.OfAsync(
            accounts,
            company,
            entries.Where(entry => own.Contains(entry.Entity)).Select(entry => AuditActors.UserOf(entry.Actor)).OfType<UserId>(),
            cancellationToken);
        return [.. entries.Select(entry => own.Contains(entry.Entity)
            ? new ExportedAuditEvent(entry.At, entry.Action, ActorLabel(entry.Actor, self, names), entry.Entity, entry.Data)
            : new ExportedAuditEvent(entry.At, entry.Action, Self, null, null))];
    }

    private static string ActorLabel(string actor, string self, IReadOnlyDictionary<UserId, string> names) =>
        string.Equals(actor, self, StringComparison.Ordinal) ? Self
        : AuditActors.UserOf(actor) is { } user && names.TryGetValue(user, out var name) ? name
        : actor;
}
