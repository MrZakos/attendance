using Attendance.Application.Audit;
using Attendance.Application.Teams;
using Attendance.Application.Teams.CreateTeam;
using Attendance.Application.Teams.RenameTeam;
using Attendance.Application.Teams.SetManagers;
using Attendance.Domain.Identity;
using Attendance.Domain.Teams;

namespace Attendance.Application.Tests;

public sealed class TeamHandlerTests
{
    private static readonly TenantId Company = new(Guid.NewGuid());
    private static readonly UserId Admin = new(Guid.NewGuid());
    private readonly FakeTeamDirectory _teams = new();
    private readonly FakeAccountDirectory _accounts = new();

    [Theory]
    [InlineData(null)]
    [InlineData("   ")]
    public async Task ATeamNeedsAName(string? name) =>
        (await Create(name)).ShouldBeOfType<TeamRejected>().Field.ShouldBe("name");

    [Fact]
    public async Task ANameWithALineBreakIsRejected() =>
        (await Create("Kitchen\nBar")).ShouldBeOfType<TeamRejected>().Field.ShouldBe("name");

    [Fact]
    public async Task ANameOverOneHundredCharactersIsRejected() =>
        (await Create(new string('k', Team.LongestName + 1))).ShouldBeOfType<TeamRejected>();

    [Fact]
    public async Task ACreatedTeamKeepsItsTrimmedNameAndIsAudited()
    {
        var created = (await Create("  Kitchen ")).ShouldBeOfType<TeamAnswered>();

        created.Team.Name.ShouldBe("Kitchen");
        var audit = _teams.Audit.ShouldHaveSingleItem();
        audit.Action.ShouldBe("team.created");
        audit.Entity.ShouldBe(AuditActors.Team(created.Team.Id));
    }

    [Fact]
    public async Task TheSameNameTwiceIsRefused()
    {
        await Create("Kitchen");

        (await Create("kitchen")).ShouldBeOfType<TeamNameTaken>();
    }

    [Fact]
    public async Task ARenameIsAuditedWithBothNames()
    {
        var team = (await Create("Kitchen")).ShouldBeOfType<TeamAnswered>().Team;

        var renamed = await new RenameTeamHandler(_teams).HandleAsync(
            new RenameTeamCommand(Company, Admin, team.Id, " Service ", FakeTeamDirectory.Version),
            TestContext.Current.CancellationToken);

        renamed.ShouldBeOfType<TeamAnswered>().Team.Name.ShouldBe("Service");
        _teams.Audit[^1].Data.ShouldContain("\"From\":\"Kitchen\"");
    }

    [Fact]
    public async Task EveryManagersChangeSetsTheCompanysRolesUnderTheLock()
    {
        var team = await TeamAsync("Floor");
        var (anna, annaUser) = Person();
        var (ben, benUser) = Person();

        (await SetManagers(team, anna.Value, ben.Value)).ShouldBeOfType<TeamAnswered>();
        _accounts.Managers.ShouldContain(annaUser);
        (await SetManagers(team, ben.Value)).ShouldBeOfType<TeamAnswered>();

        _accounts.LockedRuns.ShouldBe(2);
        _accounts.RoleSyncs.ShouldBe(2);
        _accounts.Managers.ShouldHaveSingleItem().ShouldBe(benUser);
    }

    [Fact]
    public async Task AManagerOfAnotherTeamKeepsTheRole()
    {
        var floor = await TeamAsync("Floor");
        var bar = await TeamAsync("Bar");
        var (anna, annaUser) = Person();
        await SetManagers(bar, anna.Value);

        await SetManagers(floor, anna.Value);
        await SetManagers(floor);

        _accounts.Managers.ShouldHaveSingleItem().ShouldBe(annaUser);
    }

    [Fact]
    public async Task RepeatedIdsCountOnce()
    {
        var team = await TeamAsync("Floor");
        var (anna, _) = Person();

        (await SetManagers(team, anna.Value, anna.Value)).ShouldBeOfType<TeamAnswered>().Team.Managers.ShouldBe([anna]);
    }

    [Fact]
    public async Task MissingEmptyOrTooManyIdsAreRejected()
    {
        var team = await TeamAsync("Floor");

        (await Send(team, null)).ShouldBeOfType<TeamRejected>().Field.ShouldBe("employeeIds");
        (await SetManagers(team, Guid.Empty)).ShouldBeOfType<TeamRejected>();
        (await SetManagers(team, [.. Enumerable.Range(0, SetTeamManagersHandler.MostManagers + 1).Select(_ => Guid.NewGuid())])).ShouldBeOfType<TeamRejected>();
        _accounts.LockedRuns.ShouldBe(0);
    }

    [Fact]
    public async Task RefusedChangesStillSetTheRolesFromTheLinks()
    {
        var team = await TeamAsync("Floor");
        var (anna, annaUser) = Person();
        var (ben, _) = Person();
        await SetManagers(team, anna.Value);
        _teams.Inactive.Add(ben);
        _accounts.Managers.Clear();

        (await SetManagers(team, Guid.NewGuid())).ShouldBeOfType<TeamEmployeeNotFound>();
        (await SetManagers(team, ben.Value)).ShouldBeOfType<TeamEmployeeInactive>();
        (await Send(team, [], "stale")).ShouldBeOfType<TeamStale>();

        _accounts.RoleSyncs.ShouldBe(4);
        _accounts.Managers.ShouldHaveSingleItem().ShouldBe(annaUser);
    }

    [Fact]
    public async Task AnAlreadyAppliedChangeIsAnsweredDespiteAnOldVersion()
    {
        var team = await TeamAsync("Floor");
        var (anna, annaUser) = Person();
        await SetManagers(team, anna.Value);

        (await Send(team, [anna.Value], "stale")).ShouldBeOfType<TeamAnswered>().Team.Managers.ShouldBe([anna]);

        _accounts.Managers.ShouldHaveSingleItem().ShouldBe(annaUser);
    }

    private (EmployeeId Employee, UserId User) Person()
    {
        var person = (new EmployeeId(Guid.NewGuid()), new UserId(Guid.NewGuid()));
        _teams.Accounts[person.Item1] = person.Item2;
        return person;
    }

    private async Task<TeamId> TeamAsync(string name) =>
        (await Create(name)).ShouldBeOfType<TeamAnswered>().Team.Id;

    private Task<TeamResult> Create(string? name) =>
        new CreateTeamHandler(_teams, new FakeIdGenerator()).HandleAsync(new CreateTeamCommand(Company, Admin, name), TestContext.Current.CancellationToken);

    private Task<TeamResult> SetManagers(TeamId team, params Guid[] employees) => Send(team, employees);

    private Task<TeamResult> Send(TeamId team, IReadOnlyList<Guid>? employees, string? version = FakeTeamDirectory.Version) =>
        new SetTeamManagersHandler(_teams, _accounts).HandleAsync(
            new SetTeamManagersCommand(Company, Admin, team, employees, version),
            TestContext.Current.CancellationToken);
}
