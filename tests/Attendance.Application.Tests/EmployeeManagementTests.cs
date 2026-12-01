using Attendance.Application.Employees;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Employees.DeactivateEmployee;
using Attendance.Application.Employees.EditEmployee;
using Attendance.Application.Employees.ListEmployees;
using Attendance.Application.Employees.ReactivateEmployee;
using Attendance.Application.Employees.ResetEmployeePassword;
using Attendance.Application.Employees.ResetEmployeeSecondFactor;
using Attendance.Domain.Employees;
using Attendance.Domain.Identity;
using Attendance.Domain.Teams;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Tests;

public sealed class EmployeeManagementTests
{
    private static readonly UserId Admin = new(Guid.NewGuid());
    private readonly FakeCompanyRegistry _companies = new();
    private readonly FakeAccountDirectory _accounts = new();
    private readonly FakeEmployeeRoster _roster = new();
    private readonly FakeAuditLog _audit = new();
    private readonly FakeTeamDirectory _teams = new();
    private readonly TenantId _company;

    public EmployeeManagementTests()
    {
        var tenant = new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", "muster", "Europe/Zurich", TenantSettings.Default);
        _companies.Companies[tenant.Id] = tenant;
        _company = tenant.Id;
    }

    [Fact]
    public async Task PagesFollowThePersonnelNumbers()
    {
        await HireAsync("P-3", "cara");
        await HireAsync("P-1", "anna");
        await HireAsync("P-2", "ben");

        var first = (await ListAsync(limit: 2)).ShouldBeOfType<EmployeesListed>().Page;
        var second = (await ListAsync(limit: 2, after: first.Next)).ShouldBeOfType<EmployeesListed>().Page;

        first.Items.Select(employee => employee.PersonnelNumber).ShouldBe(["P-1", "P-2"]);
        first.Next.ShouldBe("P-2");
        second.Items.ShouldHaveSingleItem().PersonnelNumber.ShouldBe("P-3");
        second.Next.ShouldBeNull();
    }

    [Fact]
    public async Task ListsFilterByTeamAndStatus()
    {
        var kitchen = Team("Kitchen");
        await HireAsync("P-1", "anna", kitchen.Value);
        var ben = await HireAsync("P-2", "ben");
        await Deactivate(ben.Employee);

        (await ListAsync(team: kitchen.Value)).ShouldBeOfType<EmployeesListed>().Page.Items.ShouldHaveSingleItem().PersonnelNumber.ShouldBe("P-1");
        (await ListAsync(status: EmployeeStatus.Inactive)).ShouldBeOfType<EmployeesListed>().Page.Items.ShouldHaveSingleItem().PersonnelNumber.ShouldBe("P-2");
    }

    [Fact]
    public async Task AListNeedsASensibleLimitStatusAndTeam()
    {
        (await ListAsync(limit: 0)).ShouldBeOfType<EmployeeListRejected>().Field.ShouldBe("limit");
        (await ListAsync(limit: ListEmployeesHandler.MostPerPage + 1)).ShouldBeOfType<EmployeeListRejected>();
        (await ListAsync(status: (EmployeeStatus)9)).ShouldBeOfType<EmployeeListRejected>().Field.ShouldBe("status");
        (await ListAsync(after: string.Empty)).ShouldBeOfType<EmployeeListRejected>().Field.ShouldBe("after");
        (await ListAsync(team: Guid.NewGuid())).ShouldBeOfType<EmployeeListTeamMissing>();
    }

    [Fact]
    public async Task AnEditNeedsTheCurrentVersionUnlessItIsAlreadyApplied()
    {
        var kitchen = Team("Kitchen");
        var anna = await HireAsync("P-1", "anna");
        var before = await ViewAsync(anna.Employee);

        (await Edit(anna.Employee, "Anna Meier", kitchen.Value, "stale")).ShouldBeOfType<EmployeeStale>();
        var edited = (await Edit(anna.Employee, " Anna Meier ", kitchen.Value, before.Version)).ShouldBeOfType<EmployeeAnswered>().Employee;
        var repeated = (await Edit(anna.Employee, "Anna Meier", kitchen.Value, before.Version)).ShouldBeOfType<EmployeeAnswered>().Employee;

        edited.DisplayName.ShouldBe("Anna Meier");
        edited.Team.ShouldBe(kitchen);
        string.Equals(edited.Version, before.Version, StringComparison.Ordinal).ShouldBeFalse();
        repeated.Version.ShouldBe(edited.Version);
        _roster.Audit.Count(entry => string.Equals(entry.Action, "employee.team-changed", StringComparison.Ordinal)).ShouldBe(1);
        _audit.CompanyEntries.Count(entry => string.Equals(entry.Entry.Action, "employee.renamed", StringComparison.Ordinal)).ShouldBe(1);
        _accounts.LockedRuns.ShouldBe(3);
    }

    [Fact]
    public async Task EachHalfOfAnEditIsCheckedAgainstItsOwnVersion()
    {
        var kitchen = Team("Kitchen");
        var anna = await HireAsync("P-1", "anna");
        var before = await ViewAsync(anna.Employee);
        await _roster.ChangeTeamAsync(_company, anna.Employee, kitchen, Note(), TestContext.Current.CancellationToken);

        var renamed = (await Edit(anna.Employee, "Anna Meier", kitchen.Value, before.Version)).ShouldBeOfType<EmployeeAnswered>().Employee;

        renamed.DisplayName.ShouldBe("Anna Meier");
        (await Edit(anna.Employee, "Anna Muster", null, before.Version)).ShouldBeOfType<EmployeeStale>();
        (await Edit(anna.Employee, "Anna Muster", kitchen.Value, before.Version)).ShouldBeOfType<EmployeeStale>();
    }

    [Fact]
    public async Task AnEditChecksItsFields()
    {
        var anna = await HireAsync("P-1", "anna");
        var version = (await ViewAsync(anna.Employee)).Version;

        (await Edit(anna.Employee, "  ", null, version)).ShouldBeOfType<EmployeeInvalid>().Field.ShouldBe("displayName");
        (await Edit(anna.Employee, "Anna\nMeier", null, version)).ShouldBeOfType<EmployeeInvalid>().Field.ShouldBe("displayName");
        (await Edit(anna.Employee, "Anna", Guid.Empty, version)).ShouldBeOfType<EmployeeTeamNotFound>();
        (await Edit(anna.Employee, "Anna", Guid.NewGuid(), version)).ShouldBeOfType<EmployeeTeamNotFound>();
        (await Edit(new EmployeeId(Guid.NewGuid()), "Anna", null, version)).ShouldBeOfType<EmployeeNotFound>();
    }

    [Fact]
    public async Task DeactivationEndsAccessAndResetsTheManagerRoles()
    {
        var anna = await HireAsync("P-1", "anna");

        var deactivated = (await Deactivate(anna.Employee)).ShouldBeOfType<EmployeeAnswered>().Employee;
        var again = (await Deactivate(anna.Employee)).ShouldBeOfType<EmployeeAnswered>().Employee;

        deactivated.Status.ShouldBe(EmployeeStatus.Inactive);
        deactivated.AccountActive.ShouldBeFalse();
        again.Version.ShouldBe(deactivated.Version);
        _accounts.Inactive.ShouldContain(deactivated.User);
        _accounts.RoleSyncs.ShouldBe(2);
        _roster.Audit.Count(entry => string.Equals(entry.Action, "employee.deactivated", StringComparison.Ordinal)).ShouldBe(1);
    }

    [Fact]
    public async Task ReactivationRestoresAccess()
    {
        var anna = await HireAsync("P-1", "anna");
        await Deactivate(anna.Employee);

        var reactivated = (await Reactivate(anna.Employee)).ShouldBeOfType<EmployeeAnswered>().Employee;

        reactivated.Status.ShouldBe(EmployeeStatus.Active);
        reactivated.AccountActive.ShouldBeTrue();
        _accounts.Inactive.ShouldNotContain(reactivated.User);
    }

    [Fact]
    public async Task APasswordResetIssuesAFreshCodeAndIsAuditedWithoutIt()
    {
        var anna = await HireAsync("P-1", "anna");
        var user = (await ViewAsync(anna.Employee)).User;
        _accounts.ActivatedUsers.Add(user);
        _accounts.Passkeys[user] = 1;
        var lockedRuns = _accounts.LockedRuns;

        var reset = (await ResetPassword(anna.Employee)).ShouldBeOfType<EmployeePasswordReset>();

        reset.Employee.ShouldBe(anna.Employee);
        reset.SignInName.ShouldBe(anna.SignInName);
        string.Equals(reset.ActivationCode.Code, anna.ActivationCode.Code, StringComparison.Ordinal).ShouldBeFalse();
        (await ViewAsync(anna.Employee)).Activated.ShouldBeTrue();
        _accounts.PasswordResets.ShouldBe([user]);
        _accounts.Passkeys.ShouldBeEmpty();
        (_accounts.LockedRuns - lockedRuns).ShouldBe(1);
        var data = AuditData("employee.password-reset");
        data.ShouldContain("\"WasActivated\":true");
        data.ShouldContain("\"Passkeys\":1");
        data.ShouldNotContain(reset.ActivationCode.Code);
    }

    [Fact]
    public async Task ARepeatedRunStillAuditsWhatTheFirstRunRemoved()
    {
        var anna = await HireAsync("P-1", "anna");
        var user = (await ViewAsync(anna.Employee)).User;
        _accounts.Authenticators.Add(user);
        _accounts.Passkeys[user] = 2;
        _accounts.RepeatLockedWork = true;

        (await ResetSecondFactor(anna.Employee)).ShouldBeOfType<EmployeeAnswered>();
        _accounts.Passkeys[user] = 1;
        (await ResetPassword(anna.Employee)).ShouldBeOfType<EmployeePasswordReset>();

        var secondFactor = AuditData("employee.second-factor-reset");
        secondFactor.ShouldContain("\"Authenticator\":true");
        secondFactor.ShouldContain("\"Passkeys\":2");
        AuditData("employee.password-reset").ShouldContain("\"Passkeys\":1");
    }

    [Fact]
    public async Task ASecondFactorResetRemovesEveryFactorAndChangesTheVersion()
    {
        var anna = await HireAsync("P-1", "anna");
        var before = await ViewAsync(anna.Employee);
        _accounts.Authenticators.Add(before.User);
        _accounts.Passkeys[before.User] = 2;

        var reset = (await ResetSecondFactor(anna.Employee)).ShouldBeOfType<EmployeeAnswered>().Employee;

        string.Equals(reset.Version, before.Version, StringComparison.Ordinal).ShouldBeFalse();
        _accounts.Authenticators.ShouldBeEmpty();
        _accounts.Passkeys.ShouldBeEmpty();
        var data = AuditData("employee.second-factor-reset");
        data.ShouldContain("\"Authenticator\":true");
        data.ShouldContain("\"Passkeys\":2");
    }

    [Fact]
    public async Task ResetsNeedAnActiveEmployee()
    {
        var anna = await HireAsync("P-1", "anna");
        await Deactivate(anna.Employee);

        (await ResetPassword(anna.Employee)).ShouldBeOfType<EmployeeInactive>();
        (await ResetSecondFactor(anna.Employee)).ShouldBeOfType<EmployeeInactive>();

        _accounts.PasswordResets.ShouldBeEmpty();
        _audit.CompanyEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task UnknownEmployeesAreNotFound()
    {
        (await Deactivate(new EmployeeId(Guid.NewGuid()))).ShouldBeOfType<EmployeeNotFound>();
        (await Reactivate(new EmployeeId(Guid.NewGuid()))).ShouldBeOfType<EmployeeNotFound>();
        (await ResetPassword(new EmployeeId(Guid.NewGuid()))).ShouldBeOfType<EmployeeNotFound>();
        (await ResetSecondFactor(new EmployeeId(Guid.NewGuid()))).ShouldBeOfType<EmployeeNotFound>();
    }

    private TeamId Team(string name)
    {
        var team = new Team(new TeamId(Guid.NewGuid()), _company, name);
        _teams.Teams[team.Id] = team;
        return team.Id;
    }

    private EmployeeReader Reader => new(_roster, _accounts);

    private static Attendance.Application.Audit.AuditEntry Note() =>
        new(Attendance.Application.Audit.AuditActors.User(Admin), "test.note", "Test/1", "{}");

    private async Task<EmployeeAdded> HireAsync(string personnelNumber, string localName, Guid? team = null) =>
        (await new AddEmployeeHandler(_companies, _accounts, _roster, _audit, new FakeIdGenerator(), _teams)
            .HandleAsync(new AddEmployeeCommand(_company, Admin, personnelNumber, $"Name {personnelNumber}", localName, team), TestContext.Current.CancellationToken))
        .ShouldBeOfType<EmployeeAdded>();

    private async Task<EmployeeView> ViewAsync(EmployeeId employee) =>
        (await Reader.FindAsync(_company, employee, TestContext.Current.CancellationToken)).ShouldNotBeNull();

    private Task<ListEmployeesResult> ListAsync(int? limit = null, string? after = null, Guid? team = null, EmployeeStatus? status = null) =>
        new ListEmployeesHandler(_roster, Reader, _teams).HandleAsync(new ListEmployeesQuery(_company, team, status, after, limit), TestContext.Current.CancellationToken);

    private Task<EmployeeResult> Edit(EmployeeId employee, string? displayName, Guid? team, string? version) =>
        new EditEmployeeHandler(Reader, _roster, _accounts, _teams, _audit)
            .HandleAsync(new EditEmployeeCommand(_company, Admin, employee, displayName, team, version), TestContext.Current.CancellationToken);

    private Task<EmployeeResult> Deactivate(EmployeeId employee) =>
        new DeactivateEmployeeHandler(Reader, _roster, _accounts, _teams)
            .HandleAsync(new DeactivateEmployeeCommand(_company, Admin, employee), TestContext.Current.CancellationToken);

    private Task<EmployeeResult> Reactivate(EmployeeId employee) =>
        new ReactivateEmployeeHandler(Reader, _roster, _accounts)
            .HandleAsync(new ReactivateEmployeeCommand(_company, Admin, employee), TestContext.Current.CancellationToken);

    private Task<EmployeeResult> ResetPassword(EmployeeId employee) =>
        new ResetEmployeePasswordHandler(Reader, _accounts, _audit)
            .HandleAsync(new ResetEmployeePasswordCommand(_company, Admin, employee), TestContext.Current.CancellationToken);

    private Task<EmployeeResult> ResetSecondFactor(EmployeeId employee) =>
        new ResetEmployeeSecondFactorHandler(Reader, _accounts, _audit)
            .HandleAsync(new ResetEmployeeSecondFactorCommand(_company, Admin, employee), TestContext.Current.CancellationToken);

    private string AuditData(string action) =>
        _audit.CompanyEntries.Where(entry => string.Equals(entry.Entry.Action, action, StringComparison.Ordinal)).ShouldHaveSingleItem().Entry.Data;
}
