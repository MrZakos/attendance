using Attendance.Domain.Identity;

namespace Attendance.Application.Teams;

public sealed record TeamView(TeamId Id, string Name, IReadOnlyList<EmployeeId> Managers, int ActiveMembers, string Version);
