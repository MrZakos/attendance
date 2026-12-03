using System.ComponentModel;
using System.Diagnostics;
using System.Text.Json;

namespace Attendance.AppHost;

internal static class NodeRequirement
{
    private static readonly TimeSpan VersionTimeout = TimeSpan.FromSeconds(15);

    public static async Task EnsureAsync(string appDirectory, CancellationToken cancellationToken)
    {
        var refusal = RefusalOf(RangeOf(appDirectory), await InstalledAsync(cancellationToken), PinnedOf(appDirectory));
        if (refusal is not null)
        {
            throw new InvalidOperationException(refusal);
        }
    }

    public static string RangeOf(string appDirectory)
    {
        using var package = JsonDocument.Parse(File.ReadAllText(Path.Combine(appDirectory, "package.json")));
        return package.RootElement.GetProperty("engines").GetProperty("node").GetString()
            ?? throw new InvalidOperationException("The web app's package.json has no engines.node range.");
    }

    public static string PinnedOf(string appDirectory) =>
        File.ReadAllText(Path.Combine(appDirectory, ".nvmrc")).Trim();

    public static string? RefusalOf(string range, string? installed, string pinned)
    {
        IReadOnlyList<NodeBound> accepted = [.. range.Split("||", StringSplitOptions.TrimEntries).Select(BoundOf)];
        if (installed is not null && VersionOf(installed) is { } version && accepted.Any(bound => bound.Accepts(version)))
        {
            return null;
        }

        var found = installed is null ? "no node on PATH answered node --version" : $"the node on PATH is {installed}";
        return $"The web app needs Node {range} (web/attendance-web/package.json, pinned to {pinned} in .nvmrc), but {found}. "
            + "Put that Node first on PATH in this terminal and run aspire run again, or set Web__DevServer=false to start without the web app.";
    }

    private static NodeBound BoundOf(string alternative)
    {
        if (alternative.StartsWith('^') && VersionOf(alternative[1..]) is { } caret)
        {
            return new NodeBound(caret, caret.Major + 1);
        }

        if (alternative.StartsWith(">=", StringComparison.Ordinal) && VersionOf(alternative[2..]) is { } atLeast)
        {
            return new NodeBound(atLeast, null);
        }

        throw new InvalidOperationException(
            $"The AppHost cannot read \"{alternative}\" in the web app's engines.node; it reads ^X.Y.Z and >=X.Y.Z joined by ||.");
    }

    private static Version? VersionOf(string text)
    {
        var release = text.Trim().TrimStart('v').Split('-', 2)[0];
        return release.Split('.').Length == 3 && Version.TryParse(release, out var version) ? version : null;
    }

    private static async Task<string?> InstalledAsync(CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo("node", "--version")
        {
            RedirectStandardOutput = true,
            UseShellExecute = false,
            CreateNoWindow = true,
        };
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        timeout.CancelAfter(VersionTimeout);
        try
        {
            using var node = Process.Start(start);
            if (node is null)
            {
                return null;
            }

            try
            {
                var output = await node.StandardOutput.ReadToEndAsync(timeout.Token);
                await node.WaitForExitAsync(timeout.Token);
                return node.ExitCode == 0 ? output.Trim() : null;
            }
            catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
            {
                node.Kill(entireProcessTree: true);
                return null;
            }
        }
        catch (Win32Exception)
        {
            return null;
        }
    }
}
