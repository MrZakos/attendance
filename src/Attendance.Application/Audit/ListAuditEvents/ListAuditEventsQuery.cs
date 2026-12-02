using Attendance.Domain.Identity;

namespace Attendance.Application.Audit.ListAuditEvents;

public sealed record ListAuditEventsQuery(TenantId Company, DateOnly From, DateOnly To, string? Actor, string? Action, string? After, int? Limit);
