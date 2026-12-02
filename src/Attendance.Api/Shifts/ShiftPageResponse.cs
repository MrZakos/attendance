namespace Attendance.Api.Shifts;

public sealed record ShiftPageResponse(ShiftListItemResponse[] Items, string? Next, string TimeZone);
