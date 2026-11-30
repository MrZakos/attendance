namespace Attendance.Infrastructure.TimeSources;

public sealed class TimeSourceOptions
{
    public const string SectionName = "TimeSources";

    public Uri TimeNowBaseAddress { get; set; } = new("https://time.now/");

    public Uri TimeFooBaseAddress { get; set; } = new("https://time.foo/");

    public TimeSpan RequestTimeout { get; set; } = TimeSpan.FromSeconds(1.5);
}
