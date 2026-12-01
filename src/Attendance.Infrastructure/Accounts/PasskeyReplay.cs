using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Identity;

namespace Attendance.Infrastructure.Accounts;

public static class PasskeyReplay
{
    public static readonly TimeSpan Window = TimeSpan.FromMinutes(10);
    private const string UsedChallengesToken = "UsedPasskeyChallenges";
    private const char EntrySeparator = ';';
    private const char FieldSeparator = ':';

    public static async Task<bool> TryConsumeAsync(UserManager<AttendanceUser> users, AttendanceUser user, string challenge, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(users);
        ArgumentNullException.ThrowIfNull(challenge);

        var hash = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(challenge)));
        var stored = await users.GetAuthenticationTokenAsync(user, TotpReplay.StateProvider, UsedChallengesToken) ?? string.Empty;
        var live = stored.Split(EntrySeparator, StringSplitOptions.RemoveEmptyEntries)
            .Select(entry => entry.Split(FieldSeparator))
            .Where(fields => fields.Length == 2 && IsLive(fields[1], now))
            .ToList();
        if (live.Exists(fields => string.Equals(fields[0], hash, StringComparison.Ordinal)))
        {
            return false;
        }

        live.Add([hash, (now + Window).ToUnixTimeSeconds().ToString(CultureInfo.InvariantCulture)]);
        var value = string.Join(EntrySeparator, live.Select(fields => string.Join(FieldSeparator, fields)));
        return (await users.SetAuthenticationTokenAsync(user, TotpReplay.StateProvider, UsedChallengesToken, value)).Succeeded;
    }

    private static bool IsLive(string expires, DateTimeOffset now) =>
        long.TryParse(expires, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seconds) && seconds > now.ToUnixTimeSeconds();
}
