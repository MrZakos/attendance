using Attendance.Domain.Identity;

namespace Attendance.Application.Teams.SetManagers;

public sealed record SetTeamManagersCommand(TenantId Company, UserId Admin, TeamId Team, IReadOnlyList<Guid>? EmployeeIds, string? ExpectedVersion);
