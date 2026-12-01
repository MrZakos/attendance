using Attendance.Domain.Teams;

namespace Attendance.Application.Teams;

public static class TeamNames
{
    public static string? Clean(string? name) => PlainText.Clean(name, Team.LongestName);
}
