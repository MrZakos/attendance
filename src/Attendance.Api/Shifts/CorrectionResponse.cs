using System.Text.Json;
using Attendance.Domain.Shifts;

namespace Attendance.Api.Shifts;

public sealed record CorrectionResponse(
    ShiftCorrectionKind Kind,
    JsonElement? Before,
    JsonElement After,
    string Reason,
    Guid ActorUserId,
    string? ActorName,
    DateTimeOffset At);
