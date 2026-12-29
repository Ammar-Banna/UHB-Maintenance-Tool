using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Does the engine's work on this device.</summary>
public sealed class WindowsHost : IHost
{
    private const string StoreApp = "appx:", RegisteredName = "app:";
    private const string StoreAppsKey =
        @"Software\Classes\Local Settings\Software\Microsoft\Windows\CurrentVersion\AppModel\Repository\Packages";

    public bool FileExists(string path) => File.Exists(path);

    public bool IsPresent(string verifyPath)
    {
        if (verifyPath.StartsWith(StoreApp, StringComparison.OrdinalIgnoreCase))
            return HasStoreApp(verifyPath[StoreApp.Length..]);
        if (verifyPath.StartsWith(RegisteredName, StringComparison.OrdinalIgnoreCase))
            return InstalledApps.IsRegistered(verifyPath[RegisteredName.Length..]);
        return PathProbe.Exists(Environment.ExpandEnvironmentVariables(verifyPath));
    }

    public Func<NewProgram?> WatchForNewProgram(string hint) => InstalledApps.Watch(hint);

    public async Task<int> RunAsync(Command command, CancellationToken cancel)
    {
        using var process = Process.Start(new ProcessStartInfo(command.FileName, command.Arguments)
        {
            UseShellExecute = false,
            CreateNoWindow = command.Hidden,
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
            Extract(zip, staging, cancel);
            MoveContents(staging, target);
        }
        finally
        {
            Directory.Delete(staging, recursive: true);
        }
    }, cancel);

    public void CreateDesktopShortcut(string target, string name)
    {
        var program = Environment.ExpandEnvironmentVariables(target);
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.CommonDesktopDirectory);
        dynamic shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell")!)!;
        var shortcut = shell.CreateShortcut(Path.Combine(desktop, name + ".lnk"));
        shortcut.TargetPath = program;
        shortcut.WorkingDirectory = Path.GetDirectoryName(program);
        shortcut.Save();
    }

    public Task DelayAsync(TimeSpan time, CancellationToken cancel) => Task.Delay(time, cancel);

    /// <summary>Packages are registered as Name_Version_Architecture__Publisher.</summary>
    private static bool HasStoreApp(string name)
    {
        using var packages = Registry.CurrentUser.OpenSubKey(StoreAppsKey);
        return packages?.GetSubKeyNames().Any(package => Wildcard.Matches(name, package.Split('_')[0])) ?? false;
    }

    private static void Extract(string zip, string folder, CancellationToken cancel)
    {
        using var archive = ZipFile.OpenRead(zip);
        foreach (var entry in archive.Entries)
        {
            cancel.ThrowIfCancellationRequested();
            var path = Path.GetFullPath(Path.Combine(folder, entry.FullName));
            var isInside = path.StartsWith(folder + Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
            if (!isInside) throw new InvalidDataException(entry.FullName);

            var isFolder = entry.Name == "";
            Directory.CreateDirectory(isFolder ? path : Path.GetDirectoryName(path)!);
            if (!isFolder) entry.ExtractToFile(path);
        }
    }

    /// <summary>Merges into folders that are already there, such as those of an older version.</summary>
    private static void MoveContents(string from, string to)
    {
        foreach (var folder in Directory.GetDirectories(from))
        {
            var target = Path.Combine(to, Path.GetFileName(folder));
            if (Directory.Exists(target)) MoveContents(folder, target);
            else Directory.Move(folder, target);
        }
        foreach (var file in Directory.GetFiles(from)) File.Move(file, Path.Combine(to, Path.GetFileName(file)), overwrite: true);
    }
}
