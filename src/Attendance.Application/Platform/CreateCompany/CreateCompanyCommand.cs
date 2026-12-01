using Attendance.Domain.Identity;

namespace Attendance.Application.Platform.CreateCompany;

public sealed record CreateCompanyCommand(string Name, string Code, string? TimeZoneId, UserId Operator);
