using Attendance.Application.Accounts;
using Attendance.Application.Shifts;
using Attendance.Application.Shifts.ListPeople;
using Attendance.Domain.Accounts;
using Attendance.Domain.Identity;

namespace Attendance.Application.Tests;

public sealed class PeopleListTests
{
    private static readonly TenantId Company = new(Guid.NewGuid());
    private static readonly UserId Manager = new(Guid.NewGuid());
    private static readonly TeamId Kitchen = new(Guid.NewGuid());
    private readonly FakeShiftViews _views = new();
    private readonly FakeAccountDirectory _accounts = new();

    [Fact]
    public async Task ThePeopleInReachComeWithTheirNamesAndTeams()
    {
        var anna = await AccountAsync("Anna");
        var ben = await AccountAsync("Ben");
        var annaEmployee = new EmployeeId(Guid.NewGuid());
        var benEmployee = new EmployeeId(Guid.NewGuid());
        _views.Reached = new Reach(
            [new ReachableTeam(Kitchen, "Kitchen")],
            [new ReachableEmployee(annaEmployee, anna, "P-1", Kitchen, true), new ReachableEmployee(benEmployee, ben, "P-2", null, false)]);

        var listed = await new ListPeopleHandler(_views, _accounts).HandleAsync(
            new ListPeopleQuery(Company, Manager, ActsAsAdmin: false),
            TestContext.Current.CancellationToken);

        _views.Audience.ShouldBe(new ShiftAudience(Manager, false));
        _accounts.Descriptions.ShouldBe(1);
        listed.Teams.ShouldHaveSingleItem().Name.ShouldBe("Kitchen");
        listed.People.ShouldBe([
            new ReachablePerson(annaEmployee, "P-1", "Anna", Kitchen, true),
            new ReachablePerson(benEmployee, "P-2", "Ben", null, false),
        ]);
    }

    [Fact]
    public async Task NoOneInReachNeedsNoNames()
    {
        var listed = await new ListPeopleHandler(_views, _accounts).HandleAsync(
            new ListPeopleQuery(Company, Manager, ActsAsAdmin: true),
            TestContext.Current.CancellationToken);

        listed.Teams.ShouldBeEmpty();
        listed.People.ShouldBeEmpty();
        _views.Audience.ShouldBe(new ShiftAudience(Manager, true));
        _accounts.Descriptions.ShouldBe(0);
    }

    private async Task<UserId> AccountAsync(string name)
    {
        SignInName.TryCreate(name.ToLowerInvariant(), "muster", out var signInName).ShouldBeTrue();
        var created = (await _accounts.CreateAsync(new NewAccount(Company, signInName, name, AccountRole.Employee), TestContext.Current.CancellationToken))
            .ShouldBeOfType<AccountCreated>();
        _accounts.DisplayNames[created.UserId] = name;
        return created.UserId;
    }
}
