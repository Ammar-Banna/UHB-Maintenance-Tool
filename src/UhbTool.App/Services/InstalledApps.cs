using System.IO;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App.Services;

/// <summary>Reads the programs registered in Windows, to find where a new one was installed.</summary>
public static class InstalledApps
{
    /// <summary>Notes what is registered now. The returned function gives the path of a program added since, or null.</summary>
    public static Func<string?> Watch()
    {
        var before = InstalledPrograms();
        return () => InstalledPrograms().Where(p => !before.ContainsKey(p.Key) && p.Value is not null).Select(p => Portable(p.Value!)).FirstOrDefault();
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
