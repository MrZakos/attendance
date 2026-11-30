using System.Text.Json;
using Microsoft.Extensions.Options;

namespace Attendance.Infrastructure.TimeSources;

internal sealed class TimeFooSource(IHttpClientFactory httpClientFactory, TimeProvider clock, IOptions<TimeSourceOptions> options)
    : HttpTimeSource(httpClientFactory, clock, options)
{
    public const string ProviderName = "time.foo";

    public override string Name => ProviderName;

    protected override Uri RequestPath(string zoneId) => new($"api/v1/now?format=iso&tz={zoneId}", UriKind.Relative);

    protected override (string ZoneId, DateTimeOffset LocalTime, DateTimeOffset UtcTime)? Parse(string body) =>
        JsonSerializer.Deserialize(body, TimeSourceJsonContext.Default.TimeFooResponse) is { Ok: true, Zone: { } zone, LocalTime: { } local, UtcTime: { } utc }
            ? (zone, local, utc)
            : null;
}
