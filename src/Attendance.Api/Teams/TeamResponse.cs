namespace Attendance.Api.Teams;

public sealed record TeamResponse(Guid Id, string Name, IReadOnlyList<Guid> Managers, int ActiveMembers, string Version);
