namespace Attendance.Gateway;

public sealed class GatewayLimits
{
    public const string SectionName = "Gateway:RateLimits";

    public int TokensPerAddress { get; set; } = 600;

    public int TokensPerSecond { get; set; } = 10;

    public int ConcurrentRequests { get; set; } = 1000;

    public long MaxRequestBodyBytes { get; set; } = 1024 * 1024;
}
