using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.Extensions.Logging;

namespace Attendance.Api.Tests;

public sealed class ApiHost : WebApplicationFactory<Program>
{
    private const string UnreachableDatabase = "Server=127.0.0.1,1;Database=none;Integrated Security=true;Encrypt=false;Connect Timeout=1";

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);

        builder.UseEnvironment("Development");
        builder.UseSetting("ConnectionStrings:attendance-api", UnreachableDatabase);
        builder.ConfigureLogging(logging => logging.ClearProviders());
    }
}
