using Attendance.Domain.Identity;
using Attendance.Domain.Teams;

namespace Attendance.Domain.Tests;

public sealed class TeamTests
{
    private static readonly TenantId Company = new(Guid.NewGuid());

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void ATeamNeedsAName(string name) =>
        Should.Throw<ArgumentException>(() => new Team(new TeamId(Guid.NewGuid()), Company, name));

    [Fact]
    public void ANameIsAtMostOneHundredCharacters()
    {
        var team = new Team(new TeamId(Guid.NewGuid()), Company, new string('k', Team.LongestName));

        Should.Throw<ArgumentOutOfRangeException>(() => team.Rename(new string('k', Team.LongestName + 1)));
        team.Name.Length.ShouldBe(Team.LongestName);
    }

    [Fact]
    public void RenamingKeepsTheTeam()
    {
        var id = new TeamId(Guid.NewGuid());
        var team = new Team(id, Company, "Kitchen");

        team.Rename("Service");

        team.Id.ShouldBe(id);
        team.Name.ShouldBe("Service");
    }
}
