namespace Attendance.Api.Shifts;

public sealed record PersonItemResponse(Guid EmployeeId, string PersonnelNumber, string? DisplayName, Guid? TeamId, bool Active);
