using Microsoft.AspNetCore.Http;

namespace Attendance.ServiceDefaults;

public static class SignInRequests
{
    public const string Path = "/auth";
    public const long LargestBody = 64 * 1024;

    public static bool Include(PathString path) => path.StartsWithSegments(Path, StringComparison.OrdinalIgnoreCase);
}
