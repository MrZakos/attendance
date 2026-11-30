using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Attendance.Infrastructure.TimeSources;

internal sealed class TimeNowSource(IHttpClientFactory httpClientFactory, TimeProvider clock, IOptions<TimeSourceOptions> options)
    : HttpTimeSource(httpClientFactory, clock, options)
{
    public const string ProviderName = "time.now";

    public override string Name => ProviderName;

    protected override Uri RequestPath(string zoneId) => new($"developer/api/timezone/{zoneId}", UriKind.Relative);

    protected override (string ZoneId, DateTimeOffset LocalTime, DateTimeOffset UtcTime)? Parse(string body) =>
        JsonSerializer.Deserialize(body, TimeSourceJsonContext.Default.TimeNowResponse) is { Zone: { } zone, LocalTime: { } local, UtcTime: { } utc }
            ? (zone, local, utc)
            : null;
}
