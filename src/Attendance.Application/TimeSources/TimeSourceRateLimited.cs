namespace Attendance.Application.TimeSources;

public sealed record TimeSourceRateLimited(string Provider, TimeSpan RetryAfter) : TimeSourceResult;
