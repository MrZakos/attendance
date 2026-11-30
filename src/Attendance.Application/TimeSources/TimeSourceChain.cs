namespace Attendance.Application.TimeSources;

public sealed record TimeSourceChain(IReadOnlyList<ITimeSource> Sources);
