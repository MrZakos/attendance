using System.Text.Json.Serialization;

namespace Attendance.Infrastructure.TimeSources;

internal sealed record TimeFooResponse(
    [property: JsonPropertyName("ok")] bool Ok,
    [property: JsonPropertyName("utc")] DateTimeOffset? UtcTime,
    [property: JsonPropertyName("tz")] string? Zone,
    [property: JsonPropertyName("value")] DateTimeOffset? LocalTime);
