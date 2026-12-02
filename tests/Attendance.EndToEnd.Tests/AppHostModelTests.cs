using Aspire.Hosting.ApplicationModel;
using Aspire.Hosting.JavaScript;
using Aspire.Hosting.Testing;

namespace Attendance.EndToEnd.Tests;

public sealed class AppHostModelTests
{
    [Fact]
    public async Task TheWebDevServerRunsFromTheAppFolderOnItsPortUnlessSwitchedOff()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        await using var standard = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>([], cancellationToken);
        await using var switchedOff = await DistributedApplicationTestingBuilder.CreateAsync<Projects.Attendance_AppHost>(["Web:DevServer=false"], cancellationToken);

        var web = standard.Resources.OfType<ViteAppResource>().ShouldHaveSingleItem();
        web.Name.ShouldBe("web");
        Path.TrimEndingDirectorySeparator(Path.GetFullPath(web.WorkingDirectory)).ShouldBe(RepositoryFiles.PathOf("web", "attendance-web"), StringCompareShould.IgnoreCase);
        File.Exists(Path.Combine(web.WorkingDirectory, "package.json")).ShouldBeTrue();
        var endpoint = web.Annotations.OfType<EndpointAnnotation>().ShouldHaveSingleItem();
        endpoint.Port.ShouldBe(5173);
        endpoint.IsProxied.ShouldBeFalse();
        switchedOff.Resources.OfType<ViteAppResource>().ShouldBeEmpty();
    }
}
