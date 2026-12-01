namespace Attendance.Api;

public static class EntityTags
{
    public static string? ExpectedVersion(HttpRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var ifMatch = request.Headers.IfMatch.ToString();
        return string.IsNullOrWhiteSpace(ifMatch) ? null : ifMatch.Trim().Trim('"');
    }

    public static void Write(HttpResponse response, string version)
    {
        ArgumentNullException.ThrowIfNull(response);

        response.Headers.ETag = $"\"{version}\"";
    }
}
