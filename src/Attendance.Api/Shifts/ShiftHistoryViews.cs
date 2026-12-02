using System.Text.Json;
using Attendance.Api.Clocking;
using Attendance.Application.Corrections.GetShiftHistory;
using Attendance.Domain.Time;

namespace Attendance.Api.Shifts;

public static class ShiftHistoryViews
{
    public static ShiftHistoryResponse Response(ShiftHistoryView view)
    {
        ArgumentNullException.ThrowIfNull(view);

        return new ShiftHistoryResponse(
            ClockViews.Shift(view.Shift, view.TimeZoneId),
            [.. view.Punches.Select(punch => new PunchResponse(punch.Kind, ClockViews.Time(ClockTime.External(punch.At, punch.Provider), view.TimeZoneId)))],
            [.. view.Corrections.Select(correction => new CorrectionResponse(
                correction.Kind,
                correction.Before is { } before ? Parse(before) : null,
                Parse(correction.After),
                correction.Reason,
                correction.Actor.Value,
                correction.ActorName,
                correction.At))]);
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}
