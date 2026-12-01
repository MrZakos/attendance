namespace Attendance.Api.Auth;

public sealed class AuthSettings
{
    public const string SectionName = "Auth";
    public static readonly TimeSpan MaximumSessionLifetime = TimeSpan.FromDays(7);

    public int SignInAttemptsPerMinute { get; set; } = 60;

    public TimeSpan SecurityStampInterval { get; set; } = TimeSpan.FromMinutes(1);

    public TimeSpan SessionIdleTimeout { get; set; } = TimeSpan.FromHours(12);

    public TimeSpan FreshSignInWindow { get; set; } = TimeSpan.FromMinutes(10);

    public string? PasskeyServerDomain { get; set; }
}
