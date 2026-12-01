namespace Attendance.Api.Auth;

public static class AuthClaims
{
    public const string Tenant = "tenant";
    public const string MfaRequired = "mfa_required";
    public const string AuthenticationMethod = "amr";
    public const string AuthenticatedAt = "auth_time";
    public const string Mfa = "mfa";
    public const string True = "true";
    public const string False = "false";
}
