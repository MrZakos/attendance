using Attendance.Testing;

namespace Attendance.Architecture.Tests;

public sealed class ReadmeTests
{
    private const string FoldStart = "<summary>The whole <code>Program.cs</code></summary>";
    private const string FoldEnd = "</details>";
    private const string CodeStart = "```csharp\n";
    private const string CodeEnd = "\n```";

    [Fact]
    public async Task TheReadmeShowsTheAppHostAsItIs()
    {
        var cancellationToken = TestContext.Current.CancellationToken;
        var readme = await ReadAsync(RepositoryFiles.PathOf("README.md"), cancellationToken);
        var program = await ReadAsync(RepositoryFiles.PathOf("src", "Attendance.AppHost", "Program.cs"), cancellationToken);

        var foldStart = readme.IndexOf(FoldStart, StringComparison.Ordinal);
        Assert.True(
            foldStart >= 0 && foldStart == readme.LastIndexOf(FoldStart, StringComparison.Ordinal),
            "README.md needs exactly one fold headed \"The whole Program.cs\".");
        var foldEnd = readme.IndexOf(FoldEnd, foldStart, StringComparison.Ordinal);
        Assert.True(foldEnd > foldStart, "The fold headed \"The whole Program.cs\" in README.md is not closed.");
        Assert.True(CSharpBlocks(readme) == 1, "README.md holds exactly one C# code block: the copy of Program.cs in its fold.");

        var fold = readme[foldStart..foldEnd];
        var codeStart = fold.IndexOf(CodeStart, StringComparison.Ordinal);
        Assert.True(codeStart >= 0, "The fold in README.md holds Program.cs in a csharp code block.");
        var code = fold[(codeStart + CodeStart.Length)..];
        var codeEnd = code.IndexOf(CodeEnd, StringComparison.Ordinal);
        Assert.True(codeEnd >= 0, "The csharp code block in the README's fold is not closed.");

        Assert.Equal(program.TrimEnd('\n'), code[..codeEnd].TrimEnd('\n'));
    }

    private static int CSharpBlocks(string text) =>
        text.Split('\n')
            .Select(line => line.TrimStart())
            .Count(line => line.StartsWith("```cs", StringComparison.OrdinalIgnoreCase) || line.StartsWith("```c#", StringComparison.OrdinalIgnoreCase));

    private static async Task<string> ReadAsync(string path, CancellationToken cancellationToken)
    {
        var text = await File.ReadAllTextAsync(path, cancellationToken);
        return text.ReplaceLineEndings("\n");
    }
}
