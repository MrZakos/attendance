namespace Attendance.Application.Accounts;

public sealed record AccountExport(
    IReadOnlyList<string> Roles,
    bool TwoStepSignIn,
    bool HasAuthenticator,
    int RecoveryCodesLeft,
    DateTimeOffset? LockedOutUntil,
    int FailedSignIns,
    IReadOnlyList<PasskeyRecord> Passkeys,
    IReadOnlyList<SessionRecord> Sessions,
    IReadOnlyList<ActivationCodeRecord> ActivationCodes);
