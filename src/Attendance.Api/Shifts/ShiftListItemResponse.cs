using Attendance.Api.Clocking;

namespace Attendance.Api.Shifts;

public sealed record ShiftListItemResponse(Guid EmployeeId, string PersonnelNumber, string? DisplayName, Guid? TeamId, ShiftResponse Shift);
