using System.Globalization;
using Attendance.Application.Accounts;
using Attendance.Application.Clocking;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Application.Shifts;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Time;

namespace Attendance.Application.Tests;

public sealed class ShiftHistoryTests
{
    private static readonly TenantId Company = new(Guid.NewGuid());
    private static readonly UserId Worker = new(Guid.NewGuid());
    private static readonly EmployeeId WorkerEmployee = new(Guid.NewGuid());
    private readonly FakeShiftScope _scope = new();
    private readonly FakeShiftHistoryReads _reads = new();
    private readonly FakeAccountDirectory _accounts = new();
    private readonly ShiftId _shift = new(Guid.NewGuid());

    public ShiftHistoryTests()
    {
        _scope.Employees[WorkerEmployee] = new ShiftOwner(WorkerEmployee, Worker, null);
        _scope.Owners[_shift] = WorkerEmployee;
        var start = ClockTime.External(DateTimeOffset.Parse("2026-11-30T08:00:00+01:00", CultureInfo.InvariantCulture), "time.now");
        _reads.Shifts[_shift] = new ShiftView(_shift, ShiftStatus.Voided, new DateOnly(2026, 11, 30), start, null, null, false, false, 1);
        _reads.Punches.Add(new PunchView(ClockEventKind.In, start.Moment, "time.now"));
    }

    [Fact]
    public async Task TheEmployeeSeesTheirOwnShiftWithEveryCorrectionAndWho()
    {
        var manager = await ManagerNamedAsync("Mia Manager");
        _reads.Corrections.Add(new CorrectionView(ShiftCorrectionKind.Voided, "{}", "{}", "Clocked in by mistake", manager, null, DateTimeOffset.UnixEpoch));

        var view = (await HistoryAsync(Worker)).ShouldBeOfType<ShiftHistoryView>();

        view.Shift.Status.ShouldBe(ShiftStatus.Voided);
        view.Punches.ShouldHaveSingleItem().Kind.ShouldBe(ClockEventKind.In);
        view.Corrections.ShouldHaveSingleItem().ActorName.ShouldBe("Mia Manager");
        view.TimeZoneId.ShouldBe("Europe/Zurich");
    }

    [Fact]
    public async Task SomeoneElsesShiftIsNotFound() =>
        (await HistoryAsync(new UserId(Guid.NewGuid()))).ShouldBeOfType<ShiftHistoryNotFound>();

    [Fact]
    public async Task AnAdminSeesAnyShift() =>
        (await HistoryAsync(new UserId(Guid.NewGuid()), admin: true)).ShouldBeOfType<ShiftHistoryView>().Corrections.ShouldBeEmpty();

    private async Task<UserId> ManagerNamedAsync(string displayName)
    {
        SignInName.TryCreate("mia", "muster", out var name).ShouldBeTrue();
        var created = (await _accounts.CreateAsync(new NewAccount(Company, name, displayName, AccountRole.Manager), TestContext.Current.CancellationToken))
            .ShouldBeOfType<AccountCreated>();
        _accounts.DisplayNames[created.UserId] = displayName;
        return created.UserId;
    }

    private Task<ShiftHistoryResult> HistoryAsync(UserId actor, bool admin = false) =>
        new GetShiftHistoryHandler(_scope, _reads, new FakeClockSettings(), _accounts).HandleAsync(
            new GetShiftHistoryQuery(Company, actor, admin, _shift),
            TestContext.Current.CancellationToken);
}
