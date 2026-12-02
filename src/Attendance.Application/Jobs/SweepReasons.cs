namespace Attendance.Application.Jobs;

public static class SweepReasons
{
    public const string MissingClockOut = "missing-clock-out";
    public const string EmployeeInactive = "employee-inactive";

    public static IReadOnlyList<string> All { get; } = [MissingClockOut, EmployeeInactive];
}
