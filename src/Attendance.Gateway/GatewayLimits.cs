namespace Attendance.Gateway;

public sealed class GatewayLimits
{
    public const string SectionName = "Gateway:RateLimits";

    public int TokensPerAddress { get; set; } = 600;

    public int TokensPerPeriod { get; set; } = 10;

    public TimeSpan TokenPeriod { get; set; } = TimeSpan.FromSeconds(1);

    public int ConcurrentRequests { get; set; } = 1000;

    public int ConcurrentRequestsPerAddress { get; set; } = 50;

    public long MaxRequestBodyBytes { get; set; } = 1024 * 1024;

    public int MinRequestBodyBytesPerSecond { get; set; } = 1024;

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(30);

    public TimeSpan ImportRequestTimeout { get; set; } = TimeSpan.FromMinutes(5);

    public bool IsValid() =>
        TokensPerAddress > 0
        && TokensPerPeriod > 0
        && TokenPeriod > TimeSpan.Zero
        && ConcurrentRequests > 0
        && ConcurrentRequestsPerAddress > 0
        && MaxRequestBodyBytes > 0
        && MinRequestBodyBytesPerSecond > 0
        && RequestTimeout > TimeSpan.Zero
        && ImportRequestTimeout >= RequestTimeout;
}
