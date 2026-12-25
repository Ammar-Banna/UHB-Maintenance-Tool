using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using UhbTool.Core;

namespace UhbTool.App.Services;

/// <param name="Window">Title of a window that appeared, if any: a sign that the options are not silent.</param>
/// <param name="InstallPath">The new program's own file as registered in Windows, or its folder when no file is named.</param>
public sealed record TrialResult(int ExitCode = 0, string? Window = null, string? InstallPath = null, bool Stopped = false, string? Error = null);

/// <summary>Installs a program once and watches what happens.</summary>
public sealed class InstallTrial(Command command, string name, bool demo)
{
    private static readonly TimeSpan Limit = TimeSpan.FromMinutes(60), RegistrationWait = TimeSpan.FromSeconds(20);

    // Off the interface thread: listing processes and reading the registry take time.
    public Task<TrialResult> RunAsync(CancellationToken cancel) => Task.Run(() => RunOnceAsync(cancel), CancellationToken.None);

    private async Task<TrialResult> RunOnceAsync(CancellationToken cancel)
    {
        if (demo)
        {
            try { await Task.Delay(1500, cancel); } catch (OperationCanceledException) { return new(Stopped: true); }
            return new(InstallPath: @"C:\Program Files\Demo");
        }

        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancel);
        limit.CancelAfter(Limit);
        try
        {
            var newProgram = InstalledApps.Watch(name);
            var running = Process.GetProcesses().Select(p => p.Id).ToHashSet();
            string? window = null;

            var install = new WindowsHost().RunAsync(command, limit.Token);
            while (await Task.WhenAny(install, Task.Delay(400, CancellationToken.None)) != install) window ??= NewWindow(running);
            var code = await install;

            // Some installers hand over to another process and exit early.
            var path = newProgram();
            for (var clock = Stopwatch.StartNew(); path is null && clock.Elapsed < RegistrationWait;)
            {
                await Task.Delay(1000, limit.Token);
                window ??= NewWindow(running);
                path = newProgram();
            }
            return new(code, window, path);
        }
        catch (OperationCanceledException) { return new(Stopped: true); }
        catch (Exception e) when (e is Win32Exception or IOException or InvalidOperationException or UnauthorizedAccessException) { return new(Error: e.Message); }
    }

    private static string? NewWindow(HashSet<int> running)
    {
        foreach (var process in Process.GetProcesses())
        {
            using (process)
            {
                try { if (!running.Contains(process.Id) && process.MainWindowHandle != 0 && process.MainWindowTitle is { Length: > 0 } title) return title; }
                catch (Exception e) when (e is InvalidOperationException or Win32Exception) { } // it has just ended
            }
        }
        return null;
    }
}
