using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Attendance.Application.Clocking;

public sealed class ClockMetrics
{
    public const string MeterName = "Attendance.Clocking";
    public const string ActionsInstrument = "attendance.clock.actions";
    public const string ActionTag = "action";
    public const string OutcomeTag = "outcome";

    private readonly Counter<long> _actions;

    public ClockMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(new MeterOptions(MeterName));
        _actions = meter.CreateCounter<long>(ActionsInstrument, "{action}", "Clock-in and clock-out requests by outcome");
    }

    public void Record(string action, string outcome) =>
        _actions.Add(1, new TagList { { ActionTag, action }, { OutcomeTag, outcome } });
}
