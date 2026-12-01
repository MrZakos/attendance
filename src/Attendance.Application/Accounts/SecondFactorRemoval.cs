namespace Attendance.Application.Accounts;

public sealed record SecondFactorRemoval(bool Authenticator, int Passkeys)
{
    public static SecondFactorRemoval None { get; } = new(Authenticator: false, Passkeys: 0);

    public SecondFactorRemoval Merge(SecondFactorRemoval? other) =>
        other is null ? this : new(Authenticator || other.Authenticator, Math.Max(Passkeys, other.Passkeys));
}
