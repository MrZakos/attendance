namespace Attendance.Application.TimeSources;

public sealed record TimeSourceFailed(string Provider, string Reason) : TimeSourceResult;
