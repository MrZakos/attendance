namespace Attendance.Api;

public static class EntityTags
{
    private const string AnyVersion = "*";

    public static string? ExpectedVersion(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ifMatch = request.Headers.IfMatch.ToString().Trim();
        return ifMatch.Length == 0 || string.Equals(ifMatch, AnyVersion, StringComparison.Ordinal) ? null : ifMatch.Trim('"');
    }

    public static void Write(HttpResponse response, string version)
    {
        ArgumentNullException.ThrowIfNull(response);

        response.Headers.ETag = $"\"{version}\"";
    }
}
