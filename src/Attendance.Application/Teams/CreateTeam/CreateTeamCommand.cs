using Attendance.Domain.Identity;

namespace Attendance.Application.Teams.CreateTeam;

public sealed record CreateTeamCommand(TenantId Company, UserId Admin, string? Name);
