namespace Attendance.Api.Shifts;

public sealed record PeopleResponse(IReadOnlyList<TeamItemResponse> Teams, IReadOnlyList<PersonItemResponse> People);
