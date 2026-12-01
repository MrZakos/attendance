namespace Attendance.Application.Accounts;

public sealed record PasswordResetIssued(IssuedActivationCode ActivationCode, int Passkeys);
