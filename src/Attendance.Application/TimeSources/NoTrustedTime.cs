namespace Attendance.Application.TimeSources;

public sealed record NoTrustedTime(IReadOnlyList<string> Attempts) : TrustedClockResult;
