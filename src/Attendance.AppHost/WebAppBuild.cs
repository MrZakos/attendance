using System.Diagnostics;
using Microsoft.Extensions.Logging;

namespace Attendance.AppHost;

internal static partial class WebAppBuild
{
    public const string StepName = "build-web";
    private const int ShownOutputCharacters = 4000;

    public static async Task RunAsync(string appDirectory, ILogger logger, CancellationToken cancellationToken)
    {
        await NodeRequirement.EnsureAsync(appDirectory, cancellationToken);
        await NpmAsync(appDirectory, "ci", logger, cancellationToken);
        await NpmAsync(appDirectory, "run build", logger, cancellationToken);
    }

    private static async Task NpmAsync(string appDirectory, string arguments, ILogger logger, CancellationToken cancellationToken)
    {
        var start = new ProcessStartInfo(NpmOnPath(), arguments)
        {
            WorkingDirectory = appDirectory,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        using var process = Process.Start(start) ?? throw new InvalidOperationException($"npm {arguments} did not start.");
        try
        {
            var output = process.StandardOutput.ReadToEndAsync(cancellationToken);
            var errors = process.StandardError.ReadToEndAsync(cancellationToken);
            await process.WaitForExitAsync(cancellationToken);
            var text = string.Concat(await output, await errors);
            if (process.ExitCode != 0)
            {
                throw new InvalidOperationException(
                    $"npm {arguments} in {appDirectory} failed with exit code {process.ExitCode}:{Environment.NewLine}{text[Math.Max(0, text.Length - ShownOutputCharacters)..]}");
            }

            LogFinished(logger, arguments);
        }
        catch (OperationCanceledException)
        {
            process.Kill(entireProcessTree: true);
            throw;
        }
    }

    private static string NpmOnPath()
    {
        var npm = OperatingSystem.IsWindows() ? "npm.cmd" : "npm";
        var directories = (Environment.GetEnvironmentVariable("PATH") ?? string.Empty).Split(Path.PathSeparator, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
        return directories.Select(directory => Path.Combine(directory, npm)).FirstOrDefault(File.Exists)
            ?? throw new InvalidOperationException($"No {npm} was found on PATH; the web app cannot be built.");
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "npm {Arguments} finished for the web app")]
    private static partial void LogFinished(ILogger logger, string arguments);
}
