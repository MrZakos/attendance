namespace Attendance.Application.Employees.ExportEmployeeData;

public sealed record ExportedAuditEvent(DateTimeOffset At, string Action, string? Actor, string? Entity, string? Data);
