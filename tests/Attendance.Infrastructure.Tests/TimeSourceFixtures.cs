namespace Attendance.Infrastructure.Tests;

internal static class TimeSourceFixtures
{
    public const string Zurich = "Europe/Zurich";

    public const string TimeNowWinter =
        """{"abbreviation":"CET","client_ip":"203.0.113.10","datetime":"2026-11-30T17:48:42.850304+01:00","day_of_week":1,"day_of_year":334,"dst":false,"dst_from":null,"dst_offset":0,"dst_until":null,"raw_offset":3600,"timezone":"Europe/Zurich","unixtime":1796057322,"utc_datetime":"2026-11-30T16:48:42.850304Z","utc_offset":"+01:00","week_number":49}""";

    public const string TimeNowSummer =
        """{"abbreviation":"CEST","client_ip":"203.0.113.10","datetime":"2026-07-15T10:00:00.123456+02:00","day_of_week":3,"day_of_year":196,"dst":true,"dst_from":"2026-03-29T01:00:00+00:00","dst_offset":3600,"dst_until":"2026-10-25T01:00:00+00:00","raw_offset":3600,"timezone":"Europe/Zurich","unixtime":1784102400,"utc_datetime":"2026-07-15T08:00:00.123456Z","utc_offset":"+02:00","week_number":29}""";

    public const string TimeFooWinter =
        """{"ok":true,"utc":"2026-11-30T18:45:18.588Z","unix":1796064318,"unix_ms":1796064318588,"tz":"Europe/Zurich","format":"iso","value":"2026-11-30T19:45:18+01:00","offset":"+01:00"}""";

    public const string TimeFooSummer =
        """{"ok":true,"utc":"2026-07-15T08:00:00.123Z","unix":1784102400,"unix_ms":1784102400123,"tz":"Europe/Zurich","format":"iso","value":"2026-07-15T10:00:00+02:00","offset":"+02:00"}""";

    public const string TimeFooNotOk = """{"ok":false,"error":"unknown time zone"}""";

    public const string Truncated = """{"datetime":"2026-11-30T17:48:42+01:00","utc_datetime":""";
}
