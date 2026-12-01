namespace Attendance.Application.Accounts;

public sealed record SecondFactorRemoval(bool Authenticator, int Passkeys);
