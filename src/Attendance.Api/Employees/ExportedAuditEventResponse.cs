using System.Text.Json;

namespace Attendance.Api.Employees;

public sealed record ExportedAuditEventResponse(DateTimeOffset At, string Action, string? Actor, string? Entity, JsonElement? Data);
