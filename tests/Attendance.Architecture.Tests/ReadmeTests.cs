using Attendance.Testing;

namespace Attendance.Architecture.Tests;

public sealed class ReadmeTests
{
    private const string FoldOpen = "<details>";
    private const string FoldStart = "<summary>The whole <code>Program.cs</code></summary>";
    private const string FoldEnd = "</details>";
    private const string CodeStart = "```csharp\n";
    private const string CodeEnd = "\n```";
    private const string AppHostLine = "DistributedApplication.CreateBuilder(args)";

    [Fact]
    public async Task TheReadmeShowsTheAppHostAsItIs()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var readme = await ReadAsync(RepositoryFiles.PathOf("README.md"), cancellationToken);
        var program = await ReadAsync(RepositoryFiles.PathOf("src", "Attendance.AppHost", "Program.cs"), cancellationToken);

        Assert.True(OccursOnce(program, AppHostLine), $"Program.cs no longer holds {AppHostLine} once; change {nameof(AppHostLine)} in this test.");
        Assert.True(OccursOnce(readme, AppHostLine), "README.md holds exactly one copy of Program.cs, in its fold.");
        Assert.True(OccursOnce(readme, FoldStart), "README.md needs exactly one fold headed \"The whole Program.cs\".");

        var foldStart = readme.IndexOf(FoldStart, StringComparison.Ordinal);
        Assert.True(
            readme[..foldStart].TrimEnd().EndsWith(FoldOpen, StringComparison.Ordinal),
            "The fold headed \"The whole Program.cs\" in README.md opens with <details>.");
        var foldEnd = readme.IndexOf(FoldEnd, foldStart, StringComparison.Ordinal);
        Assert.True(foldEnd > foldStart, "The fold headed \"The whole Program.cs\" in README.md is not closed.");
        var fold = readme[foldStart..foldEnd];
        Assert.DoesNotContain(FoldOpen, fold, StringComparison.Ordinal);

        var codeStart = fold.IndexOf(CodeStart, StringComparison.Ordinal);
        Assert.True(codeStart >= 0, "The fold in README.md holds Program.cs in a csharp code block.");
        var code = fold[(codeStart + CodeStart.Length)..];
        var codeEnd = code.IndexOf(CodeEnd, StringComparison.Ordinal);
        Assert.True(codeEnd >= 0, "The csharp code block in the README's fold is not closed.");

        Assert.Equal(program.TrimEnd('\n'), code[..codeEnd].TrimEnd('\n'));
    }

    private static bool OccursOnce(string text, string value)
    {
        var first = text.IndexOf(value, StringComparison.Ordinal);
        return first >= 0 && first == text.LastIndexOf(value, StringComparison.Ordinal);
    }

    private static async Task<string> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var text = await File.ReadAllTextAsync(path, cancellationToken);
        return text.ReplaceLineEndings("\n");
    }
}
