namespace Attendance.EndToEnd.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialTiming
{
    public const string Name = "Timing";
}
