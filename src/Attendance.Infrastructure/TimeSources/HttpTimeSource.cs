using System.Net;
using System.Net.Http.Headers;
using System.Text.Json;
using Attendance.Application.TimeSources;
using Microsoft.Extensions.Options;

namespace Attendance.Infrastructure.TimeSources;

internal abstract class HttpTimeSource(IHttpClientFactory httpClientFactory, TimeProvider clock, IOptions<TimeSourceOptions> options)
    : ITimeSource
{
    private static readonly TimeSpan DefaultRetryAfter = TimeSpan.FromMinutes(1);

    public abstract string Name { get; }

    public async ValueTask<TimeSourceResult> ReadAsync(string zoneId, CancellationToken cancellationToken)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        deadline.CancelAfter(options.Value.RequestTimeout);

        using var request = new HttpRequestMessage(HttpMethod.Get, RequestPath(zoneId));
        request.Headers.CacheControl = new CacheControlHeaderValue { NoCache = true };

        var client = httpClientFactory.CreateClient(Name);
        var sentAt = clock.GetUtcNow();
        var started = clock.GetTimestamp();
        try
        {
            using var response = await client.SendAsync(request, HttpCompletionOption.ResponseContentRead, deadline.Token);
            var roundTrip = clock.GetElapsedTime(started);

            if (response.StatusCode == HttpStatusCode.TooManyRequests)
            {
                return new TimeSourceRateLimited(Name, RetryAfter(response.Headers.RetryAfter, sentAt));
            }

            if (!response.IsSuccessStatusCode)
            {
                return new TimeSourceFailed(Name, $"HTTP {(int)response.StatusCode}");
            }

            var body = await response.Content.ReadAsStringAsync(deadline.Token);
            if (Parse(body) is not { } parts)
            {
                return new TimeSourceFailed(Name, "unexpected response");
            }

            return new TimeSourceAnswered(new TimeReading(
                Name, parts.ZoneId, parts.LocalTime, parts.UtcTime, sentAt, roundTrip, response.Headers.Age, body));
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            return new TimeSourceTimedOut(Name);
        }
        catch (HttpRequestException exception)
        {
            return new TimeSourceFailed(Name, $"network: {exception.HttpRequestError}");
        }
        catch (JsonException)
        {
            return new TimeSourceFailed(Name, "malformed response");
        }
    }

    protected abstract Uri RequestPath(string zoneId);

    protected abstract (string ZoneId, DateTimeOffset LocalTime, DateTimeOffset UtcTime)? Parse(string body);

    private static TimeSpan RetryAfter(RetryConditionHeaderValue? header, DateTimeOffset sentAt) =>
        header?.Delta ?? (header?.Date - sentAt) ?? DefaultRetryAfter;
}
