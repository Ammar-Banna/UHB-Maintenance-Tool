using System.IO;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Reads the programs registered in Windows, to find and recognise them.</summary>
public static class InstalledApps
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall";

    private static readonly (RegistryHive Hive, RegistryView View)[] Places =
    [
        (RegistryHive.LocalMachine, RegistryView.Registry64),
        (RegistryHive.LocalMachine, RegistryView.Registry32),
        (RegistryHive.CurrentUser, RegistryView.Default),
    ];

    /// <summary>Folders that differ between devices, the more exact ones first.</summary>
    private static readonly string[] Variables =
        ["LocalAppData", "AppData", "UserProfile", "ProgramFiles(x86)", "ProgramFiles", "ProgramData"];

    /// <summary>Folders shared by many programs, so finding one proves nothing.</summary>
    private static readonly string[] CommonFolders =
        ["%LocalAppData%\\Programs", "%AppData%", "%ProgramFiles(x86)%\\Common Files", "%ProgramFiles%\\Common Files", "%ProgramData%"];

    /// <summary>Notes what is registered now. The returned function finds the program added since, or null.</summary>
    /// <param name="hint">Words that the program's registered name may contain.</param>
    public static Func<NewProgram?> Watch(string hint)
    {
        var before = Read().Select(p => p.Key).ToHashSet();
        return () =>
        {
            if (ProgramNames.Choose(Read().Where(p => !before.Contains(p.Key)), hint) is not var (program, isCertain)) return null;
            var path = program.File ?? program.Folder;
            return new(path is null ? "app:" + SetupFiles.WithoutVersion(program.Name) : Portable(path), isCertain);
        };
    }

    /// <param name="pattern">The name shown in Windows' list of programs. "*" stands for part of it.</param>
    public static bool IsRegistered(string pattern) => Read().Any(p => Wildcard.Matches(pattern, p.Name));

    private static List<RegisteredProgram> Read()
    {
        var found = new List<RegisteredProgram>();
        foreach (var (hive, view) in Places)
        {
            using var root = RegistryKey.OpenBaseKey(hive, view);
            using var list = root.OpenSubKey(UninstallKey);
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
        var icon = CleanPath(entry.GetValue("DisplayIcon"));
        var isProgram = icon.EndsWith(".exe", StringComparison.OrdinalIgnoreCase)
            && !Path.GetFileName(icon).StartsWith("unins", StringComparison.OrdinalIgnoreCase);
        return isProgram && File.Exists(icon) && !IsInstallerStore(icon) ? icon : null;
    }

    private static string? Folder(RegistryKey entry)
    {
        var stated = CleanPath(entry.GetValue("InstallLocation"));
        var fromFiles = new[] { "DisplayIcon", "UninstallString" }
            .Select(value => CleanPath(entry.GetValue(value)))
            .Where(File.Exists)
            .Select(file => Path.GetDirectoryName(file)!);
        return fromFiles.Prepend(stated).FirstOrDefault(f => Directory.Exists(f) && !IsInstallerStore(f + "\\") && !IsShared(f));
    }

    /// <summary>Installers keep copies and icons in these places, which say nothing about the program.</summary>
    private static bool IsInstallerStore(string path) =>
        path.StartsWith(Environment.GetFolderPath(Environment.SpecialFolder.Windows), StringComparison.OrdinalIgnoreCase)
        || path.Contains(@"\Package Cache\", StringComparison.OrdinalIgnoreCase)
        || path.Contains(@"\InstallShield Installation Information\", StringComparison.OrdinalIgnoreCase);

    /// <summary>True for a drive, Program Files and the like, and for any folder that contains one of them.</summary>
    private static bool IsShared(string folder)
    {
        var start = folder.TrimEnd('\\') + "\\";
        return start.Length <= 3
            || CommonFolders.Any(f => (Environment.ExpandEnvironmentVariables(f) + "\\").StartsWith(start, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>Takes the path out of values such as "C:\App\app.exe",0.</summary>
    private static string CleanPath(object? value)
    {
        var text = (value as string ?? "").Trim();
        if (text.StartsWith('"')) text = text[1..].Split('"')[0];
        else if (text.LastIndexOf(',') is > 0 and var comma) text = text[..comma];
        return text.TrimEnd('\\');
    }

    /// <summary>Replaces this device's folders and the version, so the path is right on the next device and for the next version.</summary>
    public static string Portable(string path)
    {
        foreach (var variable in Variables)
        {
            var folder = Environment.GetEnvironmentVariable(variable);
            if (!string.IsNullOrEmpty(folder) && path.StartsWith(folder + "\\", StringComparison.OrdinalIgnoreCase))
                return $"%{variable}%{SetupFiles.WithoutVersion(path[folder.Length..])}";
        }
        return SetupFiles.WithoutVersion(path);
    }
}
