using Microsoft.AspNetCore.Identity;

namespace Attendance.Infrastructure.Accounts;

public sealed class TotpTokenProvider(TimeProvider clock) : IUserTwoFactorTokenProvider<AttendanceUser>
{
    public async Task<bool> CanGenerateTwoFactorTokenAsync(UserManager<AttendanceUser> manager, AttendanceUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);

        return !string.IsNullOrEmpty(await manager.GetAuthenticatorKeyAsync(user));
    }

    public Task<string> GenerateAsync(string purpose, UserManager<AttendanceUser> manager, AttendanceUser user) =>
        Task.FromResult(string.Empty);

    public async Task<bool> ValidateAsync(string purpose, string token, UserManager<AttendanceUser> manager, AttendanceUser user)
    {
        ArgumentNullException.ThrowIfNull(manager);

        var key = await manager.GetAuthenticatorKeyAsync(user);
        return !string.IsNullOrEmpty(key)
            && Totp.TryMatch(key, token, clock.GetUtcNow(), out var step)
            && await TotpReplay.TryConsumeAsync(manager, user, step);
    }
}
