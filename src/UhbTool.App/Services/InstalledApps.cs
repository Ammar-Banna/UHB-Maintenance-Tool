using System.IO;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App.Services;

/// <summary>Reads the programs registered in Windows, to find and recognise them.</summary>
public static class InstalledApps
{
    private sealed record Entry(string Key, string Name, string? File, string? Folder);

    /// <summary>Notes what is registered now. The returned function gives the verification path of a program added since, or null.</summary>
    public static Func<string?> Watch(string programName)
    {
        var before = Read().Select(e => e.Key).ToHashSet();
        // Some setups register helpers too, so an entry that shares a word with the program comes first. A file proves more than a folder.
        return () => Read().Where(e => !before.Contains(e.Key))
            .OrderByDescending(e => SetupFiles.ShareWord(e.Name, programName)).ThenBy(e => e.File is not null ? 0 : e.Folder is not null ? 1 : 2)
            .Select(e => (e.File ?? e.Folder) is { } path ? Portable(path) : "app:" + SetupFiles.WithoutVersion(e.Name)).FirstOrDefault();
    }

    /// <param name="pattern">The name shown in Windows' list of programs. "*" stands for part of it.</param>
    public static bool IsRegistered(string pattern) => Read().Any(e => SetupFiles.Matches(pattern, e.Name));

    private static List<Entry> Read()
    {
        var found = new List<Entry>();
        foreach (var (hive, view) in new[] { (RegistryHive.LocalMachine, RegistryView.Registry64), (RegistryHive.LocalMachine, RegistryView.Registry32), (RegistryHive.CurrentUser, RegistryView.Default) })
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall");
            foreach (var key in list?.GetSubKeyNames() ?? [])
            {
                using var entry = list!.OpenSubKey(key);
                if (entry?.GetValue("DisplayName") is not string name || name.Trim() == "" || entry.GetValue("SystemComponent") is 1) continue;
                found.Add(new($"{hive}{view}{key}", name.Trim(), ProgramFile(entry), Folder(entry)));
            }
        }
        return found;
    }

    /// <summary>The icon is normally taken from the program itself.</summary>
    private static string? ProgramFile(RegistryKey entry)
    {
        var icon = Clean(entry.GetValue("DisplayIcon"));
        return icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase) && File.Exists(icon) && !IsShared(icon)
            && !Path.GetFileName(icon).StartsWith("unins", StringComparison.OrdinalIgnoreCase) ? icon : null;
    }

    private static string? Folder(RegistryKey entry)
    {
        var folder = Clean(entry.GetValue("InstallLocation"));
        if (Directory.Exists(folder) && !IsShared(folder)) return folder;
        return new[] { "DisplayIcon", "UninstallString" }.Select(v => Clean(entry.GetValue(v)))
            .Where(f => File.Exists(f) && !IsShared(f)).Select(Path.GetDirectoryName).FirstOrDefault();
    }

    /// <summary>Installers keep copies and icons in these places, which say nothing about the program.</summary>
    private static bool IsShared(string path) =>
        path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)
        || new[] { @"\Package Cache\", @"\InstallShield Installation Information\" }.Any(f => path.Contains(f, StringComparison.OrdinalIgnoreCase));

    private static string Clean(object? value)
    {
        var text = (value as string ?? "").Trim();
        if (text.StartsWith('"')) text = text[1..].Split('"')[0];
        else if (text.LastIndexOf(',') is > 0 and var comma) text = text[..comma]; // "app.exe,0"
        return text.TrimEnd('\\');
    }

    /// <summary>Replaces this device's folders and the version, so the path is right on the next device and for the next version.</summary>
    public static string Portable(string path)
    {
        foreach (var name in new[] { "LocalAppData", "AppData", "UserProfile", "ProgramFiles(x86)", "ProgramFiles", "ProgramData" })
        {
            var folder = Environment.GetEnvironmentVariable(name);
            if (!string.IsNullOrEmpty(folder) && path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase)) return $"%{name}%{SetupFiles.WithoutVersion(path[folder.Length..])}";
        }
        return SetupFiles.WithoutVersion(path);
    }
}
