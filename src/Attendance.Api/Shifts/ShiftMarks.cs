using Attendance.Application.Shifts;

namespace Attendance.Api.Shifts;

public static class ShiftMarks
{
    public const string Accepted = "Use missing-clock-out, manual, corrected or voided.";

    private static readonly Dictionary<string, ShiftMark> Names = new(StringComparer.Ordinal)
    {
        ["missing-clock-out"] = ShiftMark.MissingClockOut,
        ["manual"] = ShiftMark.Manual,
        ["corrected"] = ShiftMark.Corrected,
        ["voided"] = ShiftMark.Voided,
    };

    public static bool TryParse(string? text, out ShiftMark? flag)
    {
        flag = null;
        if (text is null)
        {
            return true;
        }

        if (!Names.TryGetValue(text, out var known))
        {
            return false;
        }

        flag = known;
        return true;
    }
}
