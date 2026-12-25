using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App.Services;

/// <param name="Window">Title of a window that appeared, if any: a sign that the options are not silent.</param>
/// <param name="InstallPath">The new program's own file as registered in Windows, or its folder when no file is named.</param>
public sealed record TrialResult(int ExitCode = 0, string? Window = null, string? InstallPath = null, bool Stopped = false, string? Error = null);

/// <summary>Installs a program once and watches what happens.</summary>
public sealed class InstallTrial(Command command, bool demo)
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
            var before = InstalledPrograms();
            var running = Process.GetProcesses().Select(p => p.Id).ToHashSet();
            string? window = null;

            var install = new WindowsHost().RunAsync(command, limit.Token);
            while (await Task.WhenAny(install, Task.Delay(400, CancellationToken.None)) != install) window ??= NewWindow(running);
            var code = await install;

            // Some installers hand over to another process and exit early.
            var path = NewProgram(before);
            for (var clock = Stopwatch.StartNew(); path is null && clock.Elapsed < RegistrationWait;)
            {
                await Task.Delay(1000, limit.Token);
                window ??= NewWindow(running);
                path = NewProgram(before);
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

    /// <summary>Uninstall entries by registry key, with the program file or folder each one names.</summary>
    private static Dictionary<string, string?> InstalledPrograms()
    {
        var found = new Dictionary<string, string?>();
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var name in list?.GetSubKeyNames() ?? [])
            {
                using var entry = list!.OpenSubKey(name);
                if (entry?.GetValue("DisplayName") is not string || entry.GetValue("SystemComponent") is 1) continue;
                found[$"{hive}{view}{name}"] = Location(entry);
            }
        }
        return found;
    }

    private static string? Location(RegistryKey entry)
    {
        // The icon is normally the program itself; a file proves more than a folder.
        var icon = Clean(entry.GetValue("DisplayIcon"));
        var windows = Environment.GetFolderPath(Environment.SpecialFolder.Windows);
        if (icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) && !icon.StartsWith(windows, StringComparison.OrdinalIgnoreCase)
            && !icon.Contains("Package Cache", StringComparison.OrdinalIgnoreCase) && !Path.GetFileName(icon).StartsWith("unins", StringComparison.OrdinalIgnoreCase)) return icon;

        var folder = Clean(entry.GetValue("InstallLocation"));
        if (Directory.Exists(folder)) return folder;
        foreach (var value in new[] { "DisplayIcon", "UninstallString" })
        {
            var file = Clean(entry.GetValue(value));
            // An .msi keeps its icon in the Windows folder, which says nothing about the program.
            if (File.Exists(file) && Path.GetDirectoryName(file) is { } parent && !parent.StartsWith(windows, StringComparison.OrdinalIgnoreCase)) return parent;
        }
        return null;

        static string Clean(object? value)
        {
            var text = (value as string ?? "").Trim();
            if (text.StartsWith('"')) text = text[1..].Split('"')[0];
            else if (text.LastIndexOf(',') is > 0 and var comma) text = text[..comma]; // "app.exe,0"
            return text.TrimEnd('\\');
        }
    }

    private static string? NewProgram(Dictionary<string, string?> before) =>
        InstalledPrograms().Where(p => !before.ContainsKey(p.Key) && p.Value is not null).Select(p => Portable(p.Value!)).FirstOrDefault();

    /// <summary>Replaces this device's folders with variables, so the path is right on the next device.</summary>
    public static string Portable(string path)
    {
        foreach (var name in new[] { "LocalAppData", "AppData", "UserProfile", "ProgramFiles(x86)", "ProgramFiles", "ProgramData" })
        {
            var folder = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrEmpty(folder) && path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) return $"%{name}%{path[folder.Length..]}";
        }
        return path;
    }
}
