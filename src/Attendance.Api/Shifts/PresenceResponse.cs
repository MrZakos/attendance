namespace Attendance.Api.Shifts;

public sealed record PresenceResponse(ShiftListItemResponse[] People, string TimeZone);
