using System.Text.RegularExpressions;

namespace UhbTool.Core;

/// <summary>Decides whether a verification path proves an installation.</summary>
public static class PathProbe
{
    private static readonly EnumerationOptions Everything = new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };

    /// <summary>A file must exist; a folder must hold at least one file, because a failed setup can leave empty folders. "*" stands for part of one name.</summary>
    public static bool Exists(string path)
    {
        path = path.Replace('\\', Path.DirectorySeparatorChar);
        var star = path.IndexOf('*');
        if (star < 0) return File.Exists(path) || (Directory.Exists(path) && Directory.EnumerateFiles(path, "*", Everything).Any());

        var from = path.LastIndexOf(Path.DirectorySeparatorChar, star) + 1;
        var to = path.IndexOf(Path.DirectorySeparatorChar, star);
        var (parent, pattern, rest) = (path[..from], to < 0 ? path[from..] : path[from..to], to < 0 ? "" : path[(to + 1)..]);
        if (!Directory.Exists(parent)) return false;
        // Not the system's own matching: it also looks at old 8.3 names.
        var name = new Regex("^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        return Directory.EnumerateFileSystemEntries(parent).Where(e => name.IsMatch(Path.GetFileName(e))).Any(e => Exists(rest == "" ? e : Path.Combine(e, rest)));
    }
}
