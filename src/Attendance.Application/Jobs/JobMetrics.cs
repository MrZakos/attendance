using System.Diagnostics;
using System.Diagnostics.Metrics;

namespace Attendance.Application.Jobs;

public sealed class JobMetrics
{
    public const string MeterName = "Attendance.Jobs";
    public const string RunsInstrument = "attendance.job.runs";
    public const string FlaggedInstrument = "attendance.sweep.flagged";
    public const string JobTag = "job.name";
    public const string OutcomeTag = "outcome";
    public const string ReasonTag = "reason";
    private readonly Counter<long> _runs;
    private readonly Counter<long> _flagged;

    public JobMetrics(IMeterFactory meterFactory)
    {
        ArgumentNullException.ThrowIfNull(meterFactory);

        var meter = meterFactory.Create(new MeterOptions(MeterName));
        _runs = meter.CreateCounter<long>(RunsInstrument, "{run}", "Job runs by job and outcome");
        _flagged = meter.CreateCounter<long>(FlaggedInstrument, "{shift}", "Open shifts the missing clock-out sweep flagged, by reason");
    }

    public void Start(IEnumerable<string> jobs)
    {
        ArgumentNullException.ThrowIfNull(jobs);

        foreach (var job in jobs)
        {
            foreach (var outcome in JobOutcomes.All)
            {
                _runs.Add(0, Run(job, outcome));
            }
        }

        foreach (var reason in SweepReasons.All)
        {
            _flagged.Add(0, new TagList { { ReasonTag, reason } });
        }
    }

    public void Ran(string job, string outcome) => _runs.Add(1, Run(job, outcome));

    public void Flagged(string reason) => _flagged.Add(1, new TagList { { ReasonTag, reason } });

    private static TagList Run(string job, string outcome) => new() { { JobTag, job }, { OutcomeTag, outcome } };
}
