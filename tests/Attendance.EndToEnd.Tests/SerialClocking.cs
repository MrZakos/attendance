namespace Attendance.EndToEnd.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialClocking
{
    public const string Name = "Clocking";
}
