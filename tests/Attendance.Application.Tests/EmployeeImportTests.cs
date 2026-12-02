using Attendance.Application.Accounts;
using Attendance.Application.Employees;
using Attendance.Application.Employees.AddEmployee;
using Attendance.Application.Employees.ImportEmployees;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;
using Attendance.Domain.Teams;
using Attendance.Domain.Tenants;

namespace Attendance.Application.Tests;

public sealed class EmployeeImportTests
{
    private const string Header = "personnelNumber,displayName,localName,team\n";
    private static readonly UserId Admin = new(Guid.NewGuid());
    private readonly FakeCompanyRegistry _companies = new();
    private readonly FakeAccountDirectory _accounts = new();
    private readonly FakeEmployeeRoster _roster = new();
    private readonly FakeAuditLog _audit = new();
    private readonly FakeTeamDirectory _teams = new();
    private readonly TenantId _company;

    public EmployeeImportTests()
    {
        var tenant = new Tenant(new TenantId(Guid.NewGuid()), "Muster AG", "muster", "Europe/Zurich", TenantSettings.Default);
        _companies.Companies[tenant.Id] = tenant;
        _company = tenant.Id;
        var kitchen = new Team(new TeamId(Guid.NewGuid()), _company, "Kitchen");
        _teams.Teams[kitchen.Id] = kitchen;
    }

    [Fact]
    public async Task EachRowIsAddedWithItsOwnCode()
    {
        var rows = (await ImportAsync("personnelNumber;displayName;localName;team\nP-1;Anna Meier;anna;kitchen\nP-2;Ben Huber;ben\n")).ShouldBeOfType<EmployeesImported>().Rows;

        rows.Select(row => row.Outcome).ShouldBe([ImportOutcome.Added, ImportOutcome.Added]);
        rows.Select(row => row.SignInName).ShouldBe(["anna@muster", "ben@muster"]);
        rows.ShouldAllBe(row => row.ActivationCode != null);
        _roster.Employees.Single(employee => string.Equals(employee.PersonnelNumber, "P-1", StringComparison.Ordinal)).TeamId.ShouldBe(_teams.Teams.Keys.Single());
        _audit.CompanyEntries.ShouldContain(entry => string.Equals(entry.Entry.Action, "employees.imported", StringComparison.Ordinal));
    }

    [Fact]
    public async Task ImportingTheSameFileAgainChangesNothing()
    {
        const string File = Header + "P-1,Anna Meier,anna\nP-2,Ben Huber,ben";
        var first = (await ImportAsync(File)).ShouldBeOfType<EmployeesImported>().Rows;
        var codes = _accounts.Accounts.Values.Select(account => account.ActivationCode.Code).ToList();

        var again = (await ImportAsync(File)).ShouldBeOfType<EmployeesImported>().Rows;

        again.Select(row => row.Outcome).ShouldBe([ImportOutcome.Unchanged, ImportOutcome.Unchanged]);
        again.Select(row => row.Employee).ShouldBe(first.Select(row => row.Employee));
        again.ShouldAllBe(row => row.ActivationCode == null);
        _accounts.Accounts.Values.Select(account => account.ActivationCode.Code).ShouldBe(codes);
    }

    [Fact]
    public async Task UnknownTeamsRejectTheWholeFileAndAreListed()
    {
        var rejected = (await ImportAsync(Header + "P-1,Anna,anna,Bakery\nP-2,Ben,ben,Kitchen\nP-3,Cara,cara,bakery\nP-4,Dan,dan,Garden"))
            .ShouldBeOfType<EmployeeImportRejected>();

        rejected.UnknownTeams.ShouldBe(["Bakery", "Garden"]);
        rejected.Problems.Select(problem => problem.Line).ShouldBe([2, 4, 5]);
        _roster.Employees.ShouldBeEmpty();
    }

    [Fact]
    public async Task EveryRowProblemIsReportedAndNothingIsSaved()
    {
        await ImportAsync(Header + "P-9,Owner,owner");

        var rejected = (await ImportAsync(
                Header + "P-1,Anna,anna\n,Ben,ben\nP-1,Cara,cara\nP-4,Dan,anna\nP-5,,eve\nP-6,Fay,f ay\nP-7,Gus\nP-9,Hal,hal\nP-10,\"Ida\nIdeal\",ida\n,,,,,Jo\n\"P\n13\",Kim,kim\nP-1\u200B,Liv,liv\nP 16,Max,max"))
            .ShouldBeOfType<EmployeeImportRejected>();

        rejected.Problems.Select(problem => $"{problem.Line}:{problem.Field}:{problem.Code}").ShouldBe(
        [
            "3:personnelNumber:required",
            "4:personnelNumber:duplicate",
            "5:localName:duplicate",
            "6:displayName:invalid",
            "7:localName:invalid",
            "8:row:columns",
            "9:personnelNumber:taken",
            "10:displayName:invalid",
            "12:row:columns",
            "13:personnelNumber:invalid",
            "15:personnelNumber:invalid",
            "16:personnelNumber:invalid",
        ]);
        _roster.Employees.Count.ShouldBe(1);
    }

    [Fact]
    public async Task AFileThatCannotBeReadIsRejectedWhole() =>
        (await ImportAsync("P-1,\"Anna,anna")).ShouldBeOfType<EmployeeImportRejected>()
            .Problems.ShouldHaveSingleItem().ShouldBe(new ImportProblem(1, "file", "unterminated-quote"));

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task AnAdminsNameIsTakenBeforeAndAfterTheirFirstSignIn(bool activated)
    {
        var created = (await _accounts.CreateAsync(new NewAccount(_company, Name("boss"), "Boss", AccountRole.CompanyAdmin), TestContext.Current.CancellationToken))
            .ShouldBeOfType<AccountCreated>();
        if (activated)
        {
            _accounts.ActivatedUsers.Add(created.UserId);
        }

        var rejected = (await ImportAsync(Header + "P-1,Boss,boss")).ShouldBeOfType<EmployeeImportRejected>();

        rejected.Problems.ShouldHaveSingleItem().ShouldBe(new ImportProblem(2, "localName", "taken"));
    }

    [Fact]
    public async Task ARaceBetweenTheCheckAndTheAddFailsOnlyThatRow()
    {
        _roster.NextSave = new PersonnelNumberConflict();

        var rows = (await ImportAsync(Header + "P-1,Anna,anna\nP-2,Ben,ben")).ShouldBeOfType<EmployeesImported>().Rows;

        rows.Select(row => row.Outcome).ShouldBe([ImportOutcome.Failed, ImportOutcome.Added]);
        rows[0].Problem.ShouldBe("personnel-number-taken");
        rows[0].ActivationCode.ShouldBeNull();
        rows[1].ActivationCode.ShouldNotBeNull();
        _roster.Employees.ShouldHaveSingleItem().PersonnelNumber.ShouldBe("P-2");
    }

    [Fact]
    public async Task ASuspendedCompanyImportsNothing()
    {
        _companies.Companies[_company].Suspend();

        (await ImportAsync("P-1,Anna,anna")).ShouldBeOfType<EmployeeImportCompanyInactive>();
    }

    private static SignInName Name(string local) =>
        SignInName.TryCreate(local, "muster", out var name) ? name : throw new InvalidOperationException(local);

    private Task<EmployeeImportResult> ImportAsync(string csv)
    {
        var add = new AddEmployeeHandler(_companies, _accounts, _roster, _audit, new FakeIdGenerator(), _teams);
        return new ImportEmployeesHandler(_companies, _teams, _roster, _accounts, add, _audit)
            .HandleAsync(new ImportEmployeesCommand(_company, Admin, csv), TestContext.Current.CancellationToken);
    }
}
