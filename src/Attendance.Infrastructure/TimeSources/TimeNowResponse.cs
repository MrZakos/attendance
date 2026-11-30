using System.Text.Json.Serialization;

namespace Attendance.Infrastructure.TimeSources;

internal sealed record TimeNowResponse(
    [property: JsonPropertyName("datetime")] DateTimeOffset? LocalTime,
    [property: JsonPropertyName("utc_datetime")] DateTimeOffset? UtcTime,
    [property: JsonPropertyName("timezone")] string? Zone);
