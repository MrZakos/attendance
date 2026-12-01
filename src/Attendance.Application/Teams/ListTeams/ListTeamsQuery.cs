using Attendance.Domain.Identity;

namespace Attendance.Application.Teams.ListTeams;

public sealed record ListTeamsQuery(TenantId Company);
