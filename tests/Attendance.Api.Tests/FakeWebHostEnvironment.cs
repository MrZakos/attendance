using Microsoft.AspNetCore.Hosting;
using Microsoft.Extensions.FileProviders;

namespace Attendance.Api.Tests;

internal sealed class FakeWebHostEnvironment(string webRoot, string environmentName) : IWebHostEnvironment
{
    public string WebRootPath { get; set; } = webRoot;

    public IFileProvider WebRootFileProvider { get; set; } = new PhysicalFileProvider(webRoot);

    public string ApplicationName { get; set; } = "Attendance.Api";

    public IFileProvider ContentRootFileProvider { get; set; } = new NullFileProvider();

    public string ContentRootPath { get; set; } = webRoot;

    public string EnvironmentName { get; set; } = environmentName;
}
