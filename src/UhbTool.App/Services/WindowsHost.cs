using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using System.Text;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App.Services;

public sealed class WindowsHost : IHost
{
    public bool FileExists(string path) => File.Exists(path);

    public bool IsPresent(string verifyPath)
    {
        if (verifyPath.StartsWith("appx:", StringComparison.OrdinalIgnoreCase))
        {
            using var packages = Registry.CurrentUser.OpenSubKey(@"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages");
            return packages?.GetSubKeyNames().Any(n => n.Contains(verifyPath[5..], StringComparison.OrdinalIgnoreCase)) ?? false;
        }
        if (verifyPath.StartsWith("app:", StringComparison.OrdinalIgnoreCase)) return InstalledApps.IsRegistered(verifyPath[4..]);
        return PathProbe.Exists(Environment.ExpandEnvironmentVariables(verifyPath));
    }

    public Func<string?> WatchForNewProgram(string name) => InstalledApps.Watch(name);

    public async Task<int> RunAsync(Command command, CancellationToken cancel)
    {
        using var process = Process.Start(new ProcessStartInfo(command.FileName, command.Arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = Path.GetFileName(command.FileName) is "powershell.exe" or "winget.exe" or "powercfg.exe" or "reg.exe" or "cmd.exe",
            WorkingDirectory = command.WorkingDirectory ?? "",
        })!;
        try
        {
            await process.WaitForExitAsync(cancel);
            return process.ExitCode;
        }
        catch (OperationCanceledException)
        {
            try { process.Kill(entireProcessTree: true); }
            catch (Exception e) when (e is Win32Exception or InvalidOperationException or AggregateException) { }
            throw;
        }
    }

    /// <summary>Extracts beside the destination first, so a stopped extraction never looks like an installed program.</summary>
    public Task ExtractZipAsync(string zip, string destination, CancellationToken cancel) => Task.Run(() =>
    {
        var target = Environment.ExpandEnvironmentVariables(destination);
        Directory.CreateDirectory(target);
        var staging = Directory.CreateDirectory(Path.Combine(target, ".uhb-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            using (var archive = ZipFile.OpenRead(zip))
            {
                foreach (var entry in archive.Entries)
                {
                    cancel.ThrowIfCancellationRequested();
                    var path = Path.GetFullPath(Path.Combine(staging, entry.FullName));
                    if (!path.StartsWith(staging + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase)) throw new InvalidDataException(entry.FullName);
                    if (entry.Name == "") { Directory.CreateDirectory(path); continue; }
                    Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                    entry.ExtractToFile(path);
                }
            }
            foreach (var item in Directory.EnumerateFileSystemEntries(staging).ToList())
                Directory.Move(item, Path.Combine(target, Path.GetFileName(item)));
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }, cancel);

    public void CreateDesktopShortcut(string target, string name)
    {
        var program = Environment.ExpandEnvironmentVariables(target);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.CreateShortcut(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory), name + ".lnk"));
        shortcut.TargetPath = program;
        shortcut.WorkingDirectory = Path.GetDirectoryName(program);
        shortcut.Save();
    }

    public Task DelayAsync(TimeSpan time, CancellationToken cancel) => Task.Delay(time, cancel);

    /// <summary>Runs a PowerShell script and returns its output. Throws with the script's own message when it fails.</summary>
    public static string PowerShell(string script)
    {
        var full = "$ErrorActionPreference='Stop';$ProgressPreference='SilentlyContinue';[Console]::OutputEncoding=[Text.Encoding]::UTF8\n"
            + "try {\n" + script + "\n} catch { [Console]::Out.Write($_.Exception.Message); exit 1 }";
        using var process = Process.Start(new ProcessStartInfo("powershell.exe", "-NoProfile -NonInteractive -EncodedCommand " + Convert.ToBase64String(Encoding.Unicode.GetBytes(full)))
        {
            UseShellExecute = false, CreateNoWindow = true, RedirectStandardOutput = true, StandardOutputEncoding = Encoding.UTF8,
        })!;
        var output = process.StandardOutput.ReadToEnd().Trim();
        process.WaitForExit();
        return process.ExitCode == 0 ? output : throw new InvalidOperationException(output);
    }
}
