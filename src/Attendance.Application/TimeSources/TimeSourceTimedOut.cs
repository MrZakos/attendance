namespace Attendance.Application.TimeSources;

public sealed record TimeSourceTimedOut(string Provider) : TimeSourceResult;
