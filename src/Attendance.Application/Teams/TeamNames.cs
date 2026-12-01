using Attendance.Domain.Teams;

namespace Attendance.Application.Teams;

public static class TeamNames
{
    public static string? Clean(string? name) =>
        name?.Trim() is { Length: > 0 and <= Team.LongestName } trimmed ? trimmed : null;
}
