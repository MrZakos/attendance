using Attendance.Testing;

namespace Attendance.Architecture.Tests;

public sealed class ReadmeTests
{
    private const string CodeFence = "```";

    [Fact]
    public async Task TheReadmeShowsTheAppHostAsItIs()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var readme = await ReadAsync(RepositoryFiles.PathOf("README.md"), cancellationToken);
        var program = await ReadAsync(RepositoryFiles.PathOf("src", "Attendance.AppHost", "Program.cs"), cancellationToken);

        Assert.True(
            readme.Contains($"{CodeFence}csharp\n{program}{CodeFence}\n", StringComparison.Ordinal),
            "README.md's \"The AppHost\" block differs from src/Attendance.AppHost/Program.cs: copy the whole file into it.");
    }

    private static async Task<string> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var text = await File.ReadAllTextAsync(path, cancellationToken);
        return text.ReplaceLineEndings("\n");
    }
}
