using Attendance.Domain.Identity;

namespace Attendance.Application.Teams.RenameTeam;

public sealed record RenameTeamCommand(TenantId Company, UserId Admin, TeamId Team, string? Name, string? ExpectedVersion);
