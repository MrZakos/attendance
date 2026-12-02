using System.Globalization;
using Attendance.Application.Accounts;
using Attendance.Application.Clocking;
using Attendance.Application.Shifts;
using Attendance.Application.Shifts.GetPresence;
using Attendance.Application.Shifts.ListShifts;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Domain.Shifts;
using Attendance.Domain.Teams;
using Attendance.Domain.Time;

namespace Attendance.Application.Tests;

public sealed class ShiftViewTests
{
    private static readonly TenantId Company = new(Guid.NewGuid());
    private static readonly UserId Manager = new(Guid.NewGuid());
    private static readonly TeamId Kitchen = new(Guid.NewGuid());
    private static readonly TeamId Bar = new(Guid.NewGuid());
    private readonly FakeShiftViews _views = new();
    private readonly FakeShiftScope _scope = new();
    private readonly FakeTeamDirectory _teams = new();
    private readonly FakeAccountDirectory _accounts = new();

    public ShiftViewTests()
    {
        _scope.Managed.Add((Manager, Kitchen));
        _teams.Teams[Kitchen] = new Team(Kitchen, Company, "Kitchen");
    }

    [Fact]
    public async Task AManagerGetsAPageWithNamesAndACursorToTheNext()
    {
        _views.Rows.AddRange([await RowAsync("Anna", "2026-11-02T08:00:00+01:00"), await RowAsync("Ben", "2026-11-02T09:00:00+01:00"), await RowAsync("Cara", "2026-11-03T08:00:00+01:00")]);

        var page = (await ListAsync(limit: 2)).ShouldBeOfType<ShiftsListed>().Page;

        page.Items.Select(item => item.DisplayName).ShouldBe(["Anna", "Ben"]);
        ShiftCursor.TryDecode(page.Next!, out var cursor).ShouldBeTrue();
        cursor.ShouldBe(ShiftCursor.After(_views.Rows[1]));
        page.TimeZoneId.ShouldBe("Europe/Zurich");
        _views.Filter!.Take.ShouldBe(3);
        _views.Audience.ShouldBe(new ShiftAudience(Manager, false));
    }

    [Fact]
    public async Task TheLastPageHasNoCursor()
    {
        _views.Rows.Add(await RowAsync("Anna", "2026-11-02T08:00:00+01:00"));

        (await ListAsync(limit: 2)).ShouldBeOfType<ShiftsListed>().Page.Next.ShouldBeNull();
    }

    [Theory]
    [InlineData(0, "2026-11-01", "2026-11-30", null, "limit")]
    [InlineData(101, "2026-11-01", "2026-11-30", null, "limit")]
    [InlineData(10, "2026-11-30", "2026-11-01", null, "to")]
    [InlineData(10, "2026-11-01", "2026-12-02", null, "to")]
    [InlineData(10, "2026-11-01", "2026-11-30", "x_y", "after")]
    [InlineData(10, "2026-11-01", "2026-11-30", "12_notaguid", "after")]
    public async Task PagesRangesAndCursorsAreChecked(int limit, string from, string to, string? after, string field) =>
        (await ListAsync(limit: limit, from: from, to: to, after: after)).ShouldBeOfType<ShiftListRejected>().Field.ShouldBe(field);

    [Theory]
    [InlineData(100, "2026-11-01", "2026-12-01")]
    [InlineData(1, "2026-11-30", "2026-11-30")]
    public async Task TheLongestRangeAndTheLargestPageAreAccepted(int limit, string from, string to) =>
        (await ListAsync(limit: limit, from: from, to: to)).ShouldBeOfType<ShiftsListed>();

    [Fact]
    public async Task TheFiltersReachTheQuery()
    {
        var worker = new EmployeeId(Guid.NewGuid());
        _scope.Employees[worker] = new ShiftOwner(worker, new UserId(Guid.NewGuid()), Kitchen);

        (await ListAsync(employee: worker.Value, team: Kitchen.Value, mark: ShiftMark.MissingClockOut)).ShouldBeOfType<ShiftsListed>();

        _views.Filter!.Employee.ShouldBe(worker);
        _views.Filter.Team.ShouldBe(Kitchen);
        _views.Filter.Mark.ShouldBe(ShiftMark.MissingClockOut);
        _views.Filter.From.ShouldBe(new DateOnly(2026, 11, 1));
    }

    [Fact]
    public async Task AnEmployeeOrTeamOutsideReachIsNotFound()
    {
        var outsider = new EmployeeId(Guid.NewGuid());
        _scope.Employees[outsider] = new ShiftOwner(outsider, new UserId(Guid.NewGuid()), Bar);

        (await ListAsync(employee: outsider.Value)).ShouldBeOfType<ShiftListNotFound>();
        (await ListAsync(team: Bar.Value)).ShouldBeOfType<ShiftListNotFound>();
        (await ListAsync(team: Guid.Empty)).ShouldBeOfType<ShiftListNotFound>();
        (await ListAsync(team: Bar.Value, admin: true)).ShouldBeOfType<ShiftListNotFound>();
        (await ListAsync(team: Kitchen.Value, admin: true)).ShouldBeOfType<ShiftsListed>();
        _views.Audience.ShouldBe(new ShiftAudience(Manager, true));
    }

    [Fact]
    public async Task PresenceKeepsToTheTeamsInReach()
    {
        _views.Rows.Add(await RowAsync("Anna", "2026-11-30T08:00:00+01:00"));

        (await PresenceAsync(Bar.Value)).ShouldBeOfType<PresenceNotFound>();
        var listed = (await PresenceAsync(Kitchen.Value)).ShouldBeOfType<PresenceListed>();

        listed.People.ShouldHaveSingleItem().DisplayName.ShouldBe("Anna");
        _views.PresenceTeam.ShouldBe(Kitchen);
    }

    private async Task<ListedShift> RowAsync(string name, string start)
    {
        SignInName.TryCreate(name.ToLowerInvariant(), "muster", out var signInName).ShouldBeTrue();
        var created = (await _accounts.CreateAsync(new NewAccount(Company, signInName, name, AccountRole.Employee), TestContext.Current.CancellationToken))
            .ShouldBeOfType<AccountCreated>();
        _accounts.DisplayNames[created.UserId] = name;
        var shift = Shift.Open(new ShiftId(Guid.NewGuid()), Company, new EmployeeId(Guid.NewGuid()), ClockTime.External(DateTimeOffset.Parse(start, CultureInfo.InvariantCulture), "time.now"));
        return new ListedShift(ShiftView.From(shift), shift.EmployeeId, created.UserId, $"P-{name}", Kitchen);
    }

    private Task<ShiftListResult> ListAsync(
        int? limit = null,
        string from = "2026-11-01",
        string to = "2026-11-30",
        string? after = null,
        Guid? employee = null,
        Guid? team = null,
        bool admin = false,
        ShiftMark? mark = null) =>
        new ListShiftsHandler(_views, _scope, _teams, new FakeClockSettings(), _accounts).HandleAsync(
            new ListShiftsQuery(Company, Manager, admin, employee, team, DateOnly.Parse(from, CultureInfo.InvariantCulture), DateOnly.Parse(to, CultureInfo.InvariantCulture), mark, after, limit),
            TestContext.Current.CancellationToken);

    private Task<PresenceResult> PresenceAsync(Guid? team) =>
        new GetPresenceHandler(_views, _scope, _teams, new FakeClockSettings(), _accounts).HandleAsync(
            new GetPresenceQuery(Company, Manager, false, team),
            TestContext.Current.CancellationToken);
}
