namespace Attendance.Application.Teams;

public sealed record TeamManagersChange(TeamResult Result, IReadOnlyList<ManagerStanding> Affected);
