using Attendance.Application.Accounts;
using Attendance.Application.Employees;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Tests;

public sealed class EmployeeHandlerTests
{
    private static readonly UserId Admin = new(Guid.NewGuid());
    private readonly FakeCompanyRegistry _companies = new();
    private readonly FakeAccountDirectory _accounts = new();
    private readonly FakeEmployeeRoster _roster = new();
    private readonly FakeAuditLog _audit = new();
    private readonly FakeTeamDirectory _teams = new();
    private readonly TenantId _company;

    public EmployeeHandlerTests()
    {
        var tenant = new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", "muster", "Europe/Zurich", TenantSettings.Default);
        _companies.Companies[tenant.Id] = tenant;
        _company = tenant.Id;
    }

    [Fact]
    public async Task AnEmployeeCanJoinAnExistingTeam()
    {
        var team = new Attendance.Domain.Teams.Team(new TeamId(Guid.NewGuid()), _company, "Kitchen");
        _teams.Teams[team.Id] = team;

        (await Add("P-2001", "Anna Meier", "anna.meier", team.Id.Value)).ShouldBeOfType<EmployeeAdded>();

        _roster.Employees.ShouldHaveSingleItem().TeamId.ShouldBe(team.Id);
    }

    [Fact]
    public async Task AddingAPendingEmployeeAgainMovesThemToTheGivenTeam()
    {
        var team = new Attendance.Domain.Teams.Team(new TeamId(Guid.NewGuid()), _company, "Kitchen");
        _teams.Teams[team.Id] = team;
        (await Add("P-2003", "Cleo Muster", "cleo")).ShouldBeOfType<EmployeeAdded>();

        (await Add("P-2003", "Cleo Muster", "cleo", team.Id.Value)).ShouldBeOfType<EmployeeAdded>();

        _roster.Employees.ShouldHaveSingleItem().TeamId.ShouldBe(team.Id);
        _roster.Audit[^1].Action.ShouldBe("employee.code-reissued");
        _roster.Audit[^1].Data.ShouldContain(team.Id.Value.ToString());
        _audit.CompanyEntries.ShouldBeEmpty();
    }

    [Fact]
    public async Task AnUnknownTeamIsRefusedBeforeAnAccountIsMade()
    {
        (await Add("P-2002", "Ben Muster", "ben", Guid.NewGuid())).ShouldBeOfType<EmployeeTeamMissing>();

        _accounts.Accounts.ShouldBeEmpty();
        _roster.Employees.ShouldBeEmpty();
    }

    [Fact]
    public async Task EmployeeIsLinkedToANewAccountAndAudited()
    {
        var added = (await Add("P-1001", " Anna Meier ", "Anna.Meier")).ShouldBeOfType<EmployeeAdded>();

        added.SignInName.ShouldBe("anna.meier@muster");
        added.DisplayName.ShouldBe("Anna Meier");
        var employee = _roster.Employees.ShouldHaveSingleItem();
        employee.UserId.ShouldBe(_accounts.Accounts["anna.meier@muster"].UserId);
        employee.PersonnelNumber.ShouldBe("P-1001");
        var audit = _roster.Audit.ShouldHaveSingleItem();
        audit.Action.ShouldBe("employee.added");
        audit.Data.ShouldNotContain(added.ActivationCode.Code);
    }

    [Theory]
    [InlineData("", "Anna Meier", "anna.meier", "personnelNumber")]
    [InlineData("P-1001", " ", "anna.meier", "displayName")]
    [InlineData("P-\n1001", "Anna Meier", "anna.meier", "personnelNumber")]
    [InlineData("P-1001\u200B", "Anna Meier", "anna.meier", "personnelNumber")]
    [InlineData("P 1001", "Anna Meier", "anna.meier", "personnelNumber")]
    [InlineData("P-1001", "Anna\tMeier", "anna.meier", "displayName")]
    [InlineData("P-1001", "Anna Meier", "anna meier", "localName")]
    public async Task IncompleteRequestsAreRejectedByField(string personnelNumber, string displayName, string localName, string field) =>
        (await Add(personnelNumber, displayName, localName)).ShouldBeOfType<EmployeeRejected>().Field.ShouldBe(field);

    [Fact]
    public async Task TakenPersonnelNumberIsRefusedBeforeAnAccountExists()
    {
        await Add("P-1001", "Anna Meier", "anna.meier");

        (await Add("P-1001", "Beat Keller", "beat.keller")).ShouldBeOfType<EmployeePersonnelNumberTaken>();

        _accounts.Accounts.ShouldNotContainKey("beat.keller@muster");
    }

    [Fact]
    public async Task SignInNameOfAnEmployeeIsTaken()
    {
        await Add("P-1001", "Anna Meier", "anna.meier");

        (await Add("P-1002", "Anna Meier", "anna.meier")).ShouldBeOfType<EmployeeSignInNameTaken>();
    }

    [Fact]
    public async Task SignInNameOfAnotherKindOfAccountIsTaken()
    {
        _accounts.UnavailableNames.Add("anna.meier@muster");

        (await Add("P-1001", "Anna Meier", "anna.meier")).ShouldBeOfType<EmployeeSignInNameTaken>();
    }

    [Fact]
    public async Task HalfDoneAddIsCompletedWithANewCode()
    {
        SignInName.TryCreate("anna.meier", "muster", out var name).ShouldBeTrue();
        var first = (await _accounts.CreateAsync(new NewAccount(_company, name, "Anna Meier", AccountRole.Employee), TestContext.Current.CancellationToken))
            .ShouldBeOfType<AccountCreated>();

        var added = (await Add("P-1001", "Anna Meier", "anna.meier")).ShouldBeOfType<EmployeeAdded>();

        _roster.Employees.ShouldHaveSingleItem().UserId.ShouldBe(first.UserId);
        added.ActivationCode.ShouldNotBe(first.ActivationCode);
        _roster.Audit.ShouldHaveSingleItem().Data.ShouldContain("\"Renewed\":true");
    }

    [Fact]
    public async Task ExactRepeatGivesANewCodeWhileTheAccountIsPending()
    {
        var first = (await Add("P-1001", "Anna Meier", "anna.meier")).ShouldBeOfType<EmployeeAdded>();

        var again = (await Add("P-1001", "Anna Meier", "anna.meier")).ShouldBeOfType<EmployeeAdded>();

        again.Employee.ShouldBe(first.Employee);
        again.ActivationCode.ShouldNotBe(first.ActivationCode);
        _roster.Employees.ShouldHaveSingleItem();
        _audit.CompanyEntries.ShouldHaveSingleItem().Entry.Action.ShouldBe("employee.code-reissued");
    }

    [Fact]
    public async Task ExactRepeatOfAnActivatedEmployeeIsRefused()
    {
        await Add("P-1001", "Anna Meier", "anna.meier");
        _accounts.ActivatedUsers.Add(_roster.Employees.Single().UserId);

        (await Add("P-1001", "Anna Meier", "anna.meier")).ShouldBeOfType<EmployeePersonnelNumberTaken>();
    }

    [Fact]
    public async Task SuspendedCompanyAddsNobody()
    {
        _companies.Companies[_company].Suspend();

        (await Add("P-1001", "Anna Meier", "anna.meier")).ShouldBeOfType<EmployeeCompanyInactive>();
    }

    [Fact]
    public async Task ConflictsWhileSavingAreReported()
    {
        _roster.NextSave = new PersonnelNumberConflict();
        (await Add("P-1001", "Anna Meier", "anna.meier")).ShouldBeOfType<EmployeePersonnelNumberTaken>();

        _roster.NextSave = new AccountAlreadyEmployed();
        (await Add("P-1002", "Beat Keller", "beat.keller")).ShouldBeOfType<EmployeeSignInNameTaken>();
    }

    [Fact]
    public async Task UnknownCompanyIsMissing() =>
        (await new AddEmployeeHandler(_companies, _accounts, _roster, _audit, new FakeIdGenerator(), _teams)
            .HandleAsync(new AddEmployeeCommand(new TenantId(Guid.NewGuid()), Admin, "P-1", "Anna", "anna"), TestContext.Current.CancellationToken))
        .ShouldBeOfType<EmployeeCompanyMissing>();

    private Task<AddEmployeeResult> Add(string personnelNumber, string displayName, string localName, Guid? team = null) =>
        new AddEmployeeHandler(_companies, _accounts, _roster, _audit, new FakeIdGenerator(), _teams)
            .HandleAsync(new AddEmployeeCommand(_company, Admin, personnelNumber, displayName, localName, team), TestContext.Current.CancellationToken);
}
