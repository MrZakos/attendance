using System.Diagnostics.CodeAnalysis;
using Attendance.Application.Corrections;
using NodaTime;
using NodaTime.Text;

namespace Attendance.Api.Shifts;

public static class ManualTimes
{
    public const string Format = "Send a local time as yyyy-MM-ddTHH:mm, with :ss and an offset such as +01:00 when needed.";
    private const int DateLength = 10;
    private static readonly char[] Signs = ['+', '-'];
    private static readonly LocalDateTimePattern Minutes = LocalDateTimePattern.CreateWithInvariantCulture("uuuu'-'MM'-'dd'T'HH':'mm");
    private static readonly LocalDateTimePattern Seconds = LocalDateTimePattern.CreateWithInvariantCulture("uuuu'-'MM'-'dd'T'HH':'mm':'ss");
    private static readonly OffsetPattern Offsets = OffsetPattern.CreateWithInvariantCulture("+HH:mm");

    public static bool TryParse(string? text, [NotNullWhen(true)] out ManualTime? time)
    {
        time = null;
        var value = text?.Trim();
        if (value is not { Length: > DateLength })
        {
            return false;
        }

        var split = value.IndexOfAny(Signs, DateLength);
        Offset? offset = null;
        if (split >= 0)
        {
            var stated = Offsets.Parse(value[split..]);
            if (!stated.Success)
            {
                return false;
            }

            offset = stated.Value;
        }

        var local = split < 0 ? value : value[..split];
        var parsed = Minutes.Parse(local);
        if (!parsed.Success)
        {
            parsed = Seconds.Parse(local);
        }

        if (!parsed.Success)
        {
            return false;
        }

        time = new ManualTime(parsed.Value, offset);
        return true;
    }
}
