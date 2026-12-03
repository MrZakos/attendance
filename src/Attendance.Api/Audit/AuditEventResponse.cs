using System.Text.Json;

namespace Attendance.Api.Audit;

public sealed record AuditEventResponse(Guid Id, DateTimeOffset At, string Actor, string? ActorName, string Action, string Entity, JsonElement Data, string? CorrelationId);
