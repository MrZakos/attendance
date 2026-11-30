using Attendance.Application.TimeSources;

namespace Attendance.Application.Tests;

internal sealed class ScriptedTimeSource(string name, params TimeSourceResult[] script) : ITimeSource
{
    public string Name => name;

    public int Calls { get; private set; }

    public ValueTask<TimeSourceResult> ReadAsync(string zoneId, CancellationToken cancellationToken)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var result = script[Math.Min(Calls, script.Length - 1)];
        Calls++;
        return ValueTask.FromResult(result);
    }
}
