namespace Attendance.EndToEnd.Tests;

[CollectionDefinition(Name, DisableParallelization = true)]
public sealed class SerialJobs
{
    public const string Name = "Jobs";
}
