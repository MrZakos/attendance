namespace Attendance.Application.Shifts;

public sealed record Reach(IReadOnlyList<ReachableTeam> Teams, IReadOnlyList<ReachableEmployee> Employees);
