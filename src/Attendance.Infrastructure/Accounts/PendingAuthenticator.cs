namespace Attendance.Infrastructure.Accounts;

public sealed record PendingAuthenticator(string SharedKey, string AuthenticatorUri);
