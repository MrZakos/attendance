using System.Globalization;
using System.Text.Json;
using Attendance.Application.Accounts;
using Attendance.Application.Audit;
using Attendance.Application.Audit.ListAuditEvents;
using Attendance.Application.Clocking;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Employees;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Employees.ExportEmployeeData;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Teams;
using Attendance.Domain.Tenants;
using Attendance.Domain.Time;
using Microsoft.Extensions.Time.Testing;

namespace Attendance.Application.Tests;

public sealed class EmployeeDataExportTests
{
    private static readonly UserId Admin = new(Guid.NewGuid());
    private readonly FakeCompanyRegistry _companies = new();
    private readonly FakeAccountDirectory _accounts = new();
    private readonly FakeEmployeeRoster _roster = new();
    private readonly FakeAuditLog _audit = new();
    private readonly FakeTeamDirectory _teams = new();
    private readonly FakeAttendanceReads _attendance = new();
    private readonly FakeEmployeeDataReads _reads = new();
    private readonly FakeTimeProvider _time = new(DateTimeOffset.Parse("2026-12-02T23:30:00Z", CultureInfo.InvariantCulture));
    private readonly TenantId _company;

    public EmployeeDataExportTests()
    {
        var tenant = new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", "muster", "Europe/Zurich", TenantSettings.Default);
        _companies.Companies[tenant.Id] = tenant;
        _company = tenant.Id;
    }

    [Fact]
    public async Task AnUnknownEmployeeIsNotFoundAndNothingIsAudited()
    {
        (await ExportAsync(new EmployeeId(Guid.NewGuid()))).ShouldBeOfType<EmployeeDataExportNotFound>();

        _audit.CompanyEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task AFailingReadLeavesNoAuditRow()
    {
        var anna = await HireAsync("P-1", "anna");
        _reads.FailAuditRead = true;

        await Should.ThrowAsync<InvalidOperationException>(() => ExportAsync(anna.Id));

        _audit.CompanyEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnExportIsAuditedOnceWithItsCountsAndDatedInTheCompanyZone()
    {
        var anna = await HireAsync("P-1", "anna");
        var shift = AddShift(new DateOnly(2026, 11, 30));
        _reads.AuditEntries.Add(Entry(AuditActors.User(anna.User), "clock.in", AuditActors.Shift(shift)));

        var export = (await ExportAsync(anna.Id)).ShouldBeOfType<EmployeeDataExported>().Export;

        var (company, entry) = _audit.CompanyEntries.ShouldHaveSingleItem();
        company.ShouldBe(_company);
        entry.Actor.ShouldBe(AuditActors.User(Admin));
        entry.Action.ShouldBe(ExportEmployeeDataHandler.Action);
        entry.Entity.ShouldBe(AuditActors.Employee(anna.Id));
        using var data = JsonDocument.Parse(entry.Data);
        data.RootElement.GetProperty("Shifts").GetInt32().ShouldBe(1);
        data.RootElement.GetProperty("AuditEvents").GetInt32().ShouldBe(1);
        export.ExportedAt.ShouldBe(_time.GetUtcNow());
        export.ExportedOn.ShouldBe(new DateOnly(2026, 12, 3));
        export.TimeZoneId.ShouldBe("Europe/Zurich");
        export.Employee.PersonnelNumber.ShouldBe("P-1");
    }

    [Fact]
    public async Task ActorsShowAsSelfTheirNameOrTheSystem()
    {
        var anna = await HireAsync("P-1", "anna");
        var mona = await HireAsync("P-2", "mona");
        _accounts.DisplayNames[mona.User] = "Mona Meier";
        var shift = AddShift(new DateOnly(2026, 11, 30));
        _reads.AuditEntries.AddRange(
            Entry(AuditActors.User(anna.User), "clock.in", AuditActors.Shift(shift)),
            Entry(AuditActors.User(mona.User), "shift.corrected", AuditActors.Shift(shift)),
            Entry(AuditActors.System("missing-clock-out-sweep"), "shift.flagged", AuditActors.Shift(shift)),
            Entry(AuditActors.User(Admin), "employee.renamed", AuditActors.Employee(anna.Id)));

        var events = (await ExportAsync(anna.Id)).ShouldBeOfType<EmployeeDataExported>().Export.AuditEvents;

        events.Select(entry => entry.Actor).ShouldBe([ExportEmployeeDataHandler.Self, "Mona Meier", "system:missing-clock-out-sweep", AuditActors.User(Admin)]);
        events.ShouldAllBe(entry => entry.Entity != null && entry.Data != null);
    }

    [Fact]
    public async Task WhatThePersonDidToOthersKeepsOnlyTheTimeAndTheAction()
    {
        var anna = await HireAsync("P-1", "anna");
        var colleaguesShift = AuditActors.Shift(new ShiftId(Guid.NewGuid()));
        var other = Entry(AuditActors.User(anna.User), "shift.corrected", colleaguesShift);
        _reads.AuditEntries.Add(other);

        var exported = (await ExportAsync(anna.Id)).ShouldBeOfType<EmployeeDataExported>().Export.AuditEvents.ShouldHaveSingleItem();

        exported.ShouldBe(new ExportedAuditEvent(other.At, "shift.corrected", ExportEmployeeDataHandler.Self, null, null));
    }

    [Fact]
    public async Task ClockEventsAndCorrectionsJoinTheirShiftsWithTheCorrectorsName()
    {
        var anna = await HireAsync("P-1", "anna");
        var mona = await HireAsync("P-2", "mona");
        _accounts.DisplayNames[mona.User] = "Mona Meier";
        var first = AddShift(new DateOnly(2026, 11, 30));
        var second = AddShift(new DateOnly(2026, 12, 1));
        var unread = new ShiftId(Guid.NewGuid());
        var at = DateTimeOffset.Parse("2026-11-30T08:00:00+01:00", CultureInfo.InvariantCulture);
        _reads.Punches.AddRange(
            new PunchOnShift(first, new PunchView(ClockEventKind.In, at, "time.now")),
            new PunchOnShift(second, new PunchView(ClockEventKind.In, at.AddDays(1), "time.foo")),
            new PunchOnShift(unread, new PunchView(ClockEventKind.In, at.AddDays(2), "time.now")));
        _reads.Corrections.Add(new CorrectionOnShift(second, new CorrectionView(ShiftCorrectionKind.Corrected, "{}", "{}", "Forgot to clock out", mona.User, null, at.AddDays(1))));

        var shifts = (await ExportAsync(anna.Id)).ShouldBeOfType<EmployeeDataExported>().Export.Shifts;

        shifts.Select(history => history.Shift.Id).ShouldBe([first, second]);
        shifts[0].Punches.ShouldHaveSingleItem().Provider.ShouldBe("time.now");
        shifts[0].Corrections.ShouldBeEmpty();
        shifts[1].Punches.ShouldHaveSingleItem().Provider.ShouldBe("time.foo");
        shifts[1].Corrections.ShouldHaveSingleItem().ActorName.ShouldBe("Mona Meier");
        shifts.ShouldAllBe(history => history.TimeZoneId == "Europe/Zurich");
    }

    [Fact]
    public async Task ShiftsComeOutInTimeOrderWhateverOrderTheyAreRead()
    {
        var anna = await HireAsync("P-1", "anna");
        var later = AddShift(new DateOnly(2026, 11, 30));
        var earlier = AddShift(new DateOnly(2026, 1, 5));

        var shifts = (await ExportAsync(anna.Id)).ShouldBeOfType<EmployeeDataExported>().Export.Shifts;

        shifts.Select(history => history.Shift.Id).ShouldBe([earlier, later]);
    }

    [Fact]
    public async Task TheTeamAndTheTeamsThePersonManagesAreNamed()
    {
        var kitchen = Team("Kitchen");
        var bar = Team("Bar");
        Team("Hall");
        var anna = await HireAsync("P-1", "anna", kitchen.Value);
        _teams.Managers[bar] = [anna.Id];

        var export = (await ExportAsync(anna.Id)).ShouldBeOfType<EmployeeDataExported>().Export;

        export.Team.ShouldNotBeNull().Name.ShouldBe("Kitchen");
        export.ManagedTeams.Select(team => team.Name).ShouldBe(["Bar"]);
    }

    [Fact]
    public async Task TheAccountComesFromTheDirectory()
    {
        var anna = await HireAsync("P-1", "anna");
        var account = new AccountExport(["Employee"], true, true, 9, null, 0, [], [], []);
        _accounts.Exports[anna.User] = account;

        (await ExportAsync(anna.Id)).ShouldBeOfType<EmployeeDataExported>().Export.Account.ShouldBe(account);
    }

    private static AuditEntryView Entry(string actor, string action, string entity) =>
        new(new AuditEventId(Guid.NewGuid()), DateTimeOffset.Parse("2026-11-30T09:00:00Z", CultureInfo.InvariantCulture), actor, action, entity, "{}", null);

    private ShiftId AddShift(DateOnly workDate)
    {
        var id = new ShiftId(Guid.NewGuid());
        var start = ClockTime.External(new DateTimeOffset(workDate.ToDateTime(new TimeOnly(8, 0)), TimeSpan.FromHours(1)), "time.now");
        _attendance.Shifts.Add(new ShiftView(id, ShiftStatus.Open, workDate, start, null, null, false, false, 1));
        return id;
    }

    private TeamId Team(string name)
    {
        var team = new Team(new TeamId(Guid.NewGuid()), _company, name);
        _teams.Teams[team.Id] = team;
        return team.Id;
    }

    private async Task<EmployeeView> HireAsync(string personnelNumber, string localName, Guid? team = null)
    {
        var added = (await new AddEmployeeHandler(_companies, _accounts, _roster, _audit, new FakeIdGenerator(), _teams)
            .HandleAsync(new AddEmployeeCommand(_company, Admin, personnelNumber, $"Name {personnelNumber}", localName, team), TestContext.Current.CancellationToken))
            .ShouldBeOfType<EmployeeAdded>();
        _audit.CompanyEntries.Clear();
        return (await new EmployeeReader(_roster, _accounts).FindAsync(_company, added.Employee, TestContext.Current.CancellationToken)).ShouldNotBeNull();
    }

    private Task<EmployeeDataExportResult> ExportAsync(EmployeeId employee) =>
        new ExportEmployeeDataHandler(new EmployeeReader(_roster, _accounts), _accounts, _teams, _attendance, _reads, new FakeClockSettings(), _audit, _time)
            .HandleAsync(new ExportEmployeeDataCommand(_company, Admin, employee), TestContext.Current.CancellationToken);
}
