namespace Attendance.Api.Employees;

public sealed record ExportedAccountResponse(
    string[] Roles,
    bool TwoStepSignIn,
    bool Authenticator,
    int RecoveryCodesLeft,
    DateTimeOffset? LockedOutUntil,
    int FailedSignIns,
    ExportedPasskeyResponse[] Passkeys,
    ExportedSessionResponse[] Sessions,
    ExportedActivationCodeResponse[] ActivationCodes);
