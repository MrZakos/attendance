namespace Attendance.Api;

public static class ProblemCodes
{
    public static void AddDefault(ProblemDetailsContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        var extensions = context.ProblemDetails.Extensions;
        if (!extensions.ContainsKey(Problems.CodeExtension))
        {
            extensions[Problems.CodeExtension] = For(context.ProblemDetails.Status ?? context.HttpContext.Response.StatusCode);
        }
    }

    public static string For(int status) => status switch
    {
        StatusCodes.Status400BadRequest => "invalid-request",
        StatusCodes.Status401Unauthorized => "authentication-required",
        StatusCodes.Status403Forbidden => "forbidden",
        StatusCodes.Status404NotFound => "not-found",
        StatusCodes.Status405MethodNotAllowed => "method-not-allowed",
        StatusCodes.Status409Conflict => "conflict",
        StatusCodes.Status413PayloadTooLarge => "request-too-large",
        StatusCodes.Status415UnsupportedMediaType => "unsupported-media-type",
        StatusCodes.Status429TooManyRequests => "rate-limited",
        StatusCodes.Status503ServiceUnavailable => "service-unavailable",
        >= StatusCodes.Status500InternalServerError => "server-error",
        _ => "request-failed",
    };
}
