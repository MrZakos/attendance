namespace Attendance.Application.Corrections;

public static class CorrectionCodes
{
    public const int NotFound = 404;
    public const int PreconditionFailed = 412;
    public const string InvalidRequest = "invalid-request";
    public const string TimeSkipped = "time-skipped";
    public const string OffsetRequired = "offset-required";
    public const string OffsetInvalid = "offset-invalid";
    public const string TimeInFuture = "time-in-future";
    public const string EndNotAfterStart = "end-not-after-start";
    public const string ShiftTooLong = "shift-too-long";
    public const string ShiftOverlaps = "shift-overlaps";
    public const string ShiftVoided = "shift-voided";
    public const string NotFoundCode = "not-found";
    public const string StaleVersion = "stale-version";
}
