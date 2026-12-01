using System.Globalization;
using Microsoft.AspNetCore.Identity;

namespace Attendance.Infrastructure.Accounts;

internal static class TotpReplay
{
    public const string StateProvider = "[Attendance]";
    private const string LastStepToken = "LastTotpStep";

    public static async Task<bool> TryConsumeAsync(UserManager<AttendanceUser> users, AttendanceUser user, long step)
    {
        var last = await users.GetAuthenticationTokenAsync(user, StateProvider, LastStepToken);
        if (long.TryParse(last, NumberStyles.Integer, CultureInfo.InvariantCulture, out var lastStep) && step <= lastStep)
        {
            return false;
        }

        return (await RecordAsync(users, user, step)).Succeeded;
    }

    public static Task<IdentityResult> RecordAsync(UserManager<AttendanceUser> users, AttendanceUser user, long step) =>
        users.SetAuthenticationTokenAsync(user, StateProvider, LastStepToken, step.ToString(CultureInfo.InvariantCulture));
}
