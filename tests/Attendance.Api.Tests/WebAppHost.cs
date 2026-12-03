using Attendance.Api.Auth;
using Attendance.Api.WebApp;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace Attendance.Api.Tests;

public sealed class WebAppHost : WebApplicationFactory<Program>
{
    public const string Template = $"<!doctype html><meta property=\"csp-nonce\" nonce=\"{WebAppShell.NoncePlaceholder}\"><script type=\"module\" nonce=\"{WebAppShell.NoncePlaceholder}\" src=\"/assets/app.js\"></script>";
    public const string Script = "export const app = 1;";

    private const string UnreachableDatabase = "Server=127.0.0.1,1;Database=none;Integrated Security=true;Encrypt=false;Connect Timeout=1";
    private readonly DirectoryInfo _webRoot = Directory.CreateTempSubdirectory("attendance-webroot");

    public WebAppHost()
    {
        File.WriteAllText(Path.Combine(_webRoot.FullName, WebAppShell.IndexFile), Template);
        File.WriteAllText(Path.Combine(_webRoot.FullName, "manifest.webmanifest"), "{\"name\":\"Attendance\"}");
        var assets = Directory.CreateDirectory(Path.Combine(_webRoot.FullName, "assets"));
        File.WriteAllText(Path.Combine(assets.FullName, "app.js"), Script);
    }

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Production");
        builder.UseWebRoot(_webRoot.FullName);
        builder.UseSetting("ConnectionStrings:attendance-api", UnreachableDatabase);
        builder.UseSetting("Gateway:TrustedNetworks:0", "127.0.0.0/8");
        builder.UseSetting("Auth:PasskeyServerDomain", "attendance.example");
        builder.UseSetting(KeyRingProtection.KeyIdSetting, "https://attendance.vault.azure.net/keys/data-protection");
        builder.ConfigureLogging(logging => logging.ClearProviders());
    }

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing && _webRoot.Exists)
        {
            _webRoot.Delete(recursive: true);
        }
    }
}
