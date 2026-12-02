using System.Globalization;

namespace Attendance.Api.WebApp;

public sealed class ClientRoute : IRouteConstraint
{
    public const string Name = "client";

    public static IReadOnlyList<string> ReservedPrefixes { get; } = ["api", "auth", "openapi", "scalar", "health", "alive"];

    public static bool IsClientPath(string? path)
    {
        var first = (path ?? string.Empty).TrimStart('/').Split('/', 2)[0];
        return !ReservedPrefixes.Contains(first, StringComparer.OrdinalIgnoreCase);
    }

    public bool Match(HttpContext? httpContext, IRouter? route, string routeKey, RouteValueDictionary values, RouteDirection routeDirection)
    {
        ArgumentNullException.ThrowIfNull(values);

        return IsClientPath(values.TryGetValue(routeKey, out var value) ? Convert.ToString(value, CultureInfo.InvariantCulture) : null);
    }
}
