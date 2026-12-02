using System.Security.Cryptography;

namespace Attendance.Api.WebApp;

public sealed class WebAppShell(IWebHostEnvironment environment)
{
    public const string NoncePlaceholder = "CSP_NONCE";
    public const string IndexFile = "index.html";
    public const string NotBuiltCode = "web-app-not-built";
    private const int NonceBytes = 16;

    private string? _cached;

    public static string Policy(string nonce) =>
        $"default-src 'self'; style-src 'self' 'nonce-{nonce}'; object-src 'none'; base-uri 'none'; form-action 'self'; frame-ancestors 'none'";

    public async Task<IResult> ServeAsync(HttpContext context)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (await TemplateAsync(context.RequestAborted) is not { } template)
        {
            return Problems.Of(StatusCodes.Status404NotFound, NotBuiltCode, "The web app is not built; run npm run build in web/attendance-web.");
        }

        var nonce = Convert.ToBase64String(RandomNumberGenerator.GetBytes(NonceBytes));
        context.Response.Headers.ContentSecurityPolicy = Policy(nonce);
        context.Response.Headers.CacheControl = "no-cache";
        return TypedResults.Content(template.Replace(NoncePlaceholder, nonce, StringComparison.Ordinal), "text/html; charset=utf-8");
    }

    private async Task<string?> TemplateAsync(CancellationToken cancellationToken)
    {
        if (_cached is { } cached && !environment.IsDevelopment())
        {
            return cached;
        }

        var file = environment.WebRootFileProvider.GetFileInfo(IndexFile);
        if (!file.Exists || file.PhysicalPath is null)
        {
            return null;
        }

        var template = await File.ReadAllTextAsync(file.PhysicalPath, cancellationToken);
        _cached = template;
        return template;
    }
}
