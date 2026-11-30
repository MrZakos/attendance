namespace Attendance.Application.TimeSources;

public sealed record TimeSourceAnswered(TimeReading Reading) : TimeSourceResult;
