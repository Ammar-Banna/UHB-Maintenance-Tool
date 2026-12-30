using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using UhbTool.Core;

namespace UhbTool.App;

public enum TrialEnd { Finished, Stopped, TimedOut, Error }

/// <param name="Window">Title of a window that appeared, if any: a sign that the options are not silent.</param>
/// <param name="VerifyPath">Where the new program can be found on the next device.</param>
public sealed record TrialResult(TrialEnd End, int ExitCode = 0, string? Window = null, string? VerifyPath = null, string? Error = null);

/// <summary>Installs a program once and watches what happens.</summary>
/// <param name="hint">Words that the program's registered name may contain.</param>
public sealed class InstallTrial(Command command, string hint)
{
    public static readonly TimeSpan Limit = TimeSpan.FromMinutes(60);
    private static readonly TimeSpan RegistrationWait = TimeSpan.FromSeconds(20);

    // Off the interface thread: listing processes and reading the registry take time.
    public Task<TrialResult> RunAsync(CancellationToken cancel) => Task.Run(() => RunLimitedAsync(cancel), CancellationToken.None);

    private async Task<TrialResult> RunLimitedAsync(CancellationToken cancel)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Limit);
        try { return await InstallAsync(limit.Token); }
        catch (OperationCanceledException) { return new(cancel.IsCancellationRequested ? TrialEnd.Stopped : TrialEnd.TimedOut); }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException)
        {
            return new(TrialEnd.Error, Error: e.Message);
        }
    }

    private async Task<TrialResult> InstallAsync(CancellationToken cancel)
    {
        var findNew = InstalledApps.Watch(hint);
        var running = Process.GetProcesses().Select(p => p.Id).ToHashSet();
        string? window = null;

        var install = new WindowsHost().RunAsync(command, cancel);
        while (await Task.WhenAny(install, Task.Delay(400, CancellationToken.None)) != install) window ??= NewWindow(running);
        var code = await install;

        // Some installers hand over to another process and exit early.
        var program = findNew();
        for (var clock = Stopwatch.StartNew(); program is not { IsCertain: true } && clock.Elapsed < RegistrationWait;)
        {
            await Task.Delay(1000, cancel);
            window ??= NewWindow(running);
            program = findNew();
        }

        // After an error, something unrelated that appeared proves nothing.
        var isProof = program is { IsCertain: true } || ExitCode.Meaning(code) is ExitMeaning.Success or ExitMeaning.RestartNeeded;
        return new(TrialEnd.Finished, code, window, isProof ? program?.VerifyPath : null);
    }

    private static string? NewWindow(HashSet<int> running)
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try
                {
                    if (!running.Contains(process.Id) && process.MainWindowHandle != 0 && process.MainWindowTitle is { Length: > 0 } title)
                        return title;
                }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { } // it has just ended
            }
        }
        return null;
    }
}
