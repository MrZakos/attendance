namespace Attendance.Api.Platform;

public sealed record CreateCompanyRequest(string? Name, string? Code, string? TimeZoneId = null);
