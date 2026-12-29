using System.Text.RegularExpressions;

namespace UhbTool.Core;

/// <summary>Decides whether a verification path proves an installation.</summary>
public static class PathProbe
{
    private static readonly EnumerationOptions Everything =
        new() { RecurseSubdirectories = true, IgnoreInaccessible = true, AttributesToSkip = 0 };

    /// <summary>
    /// A file must exist; a folder must hold at least one file, because a failed setup can leave empty folders.
    /// "*" stands for part of one name.
    /// </summary>
    public static bool Exists(string path)
    {
        path = path.Replace('\\', Path.DirectorySeparatorChar);
        var star = path.IndexOf('*');
        if (star < 0) return File.Exists(path) || HoldsAnyFile(path);

        // Split at the first name with a star: parent \ pattern \ rest
        var nameStart = path.LastIndexOf(Path.DirectorySeparatorChar, star) + 1;
        var nameEnd = path.IndexOf(Path.DirectorySeparatorChar, star);
        var parent = path[..nameStart];
        var pattern = nameEnd < 0 ? path[nameStart..] : path[nameStart..nameEnd];
        var rest = nameEnd < 0 ? "" : path[(nameEnd + 1)..];

        return Directory.Exists(parent)
            && Directory.EnumerateFileSystemEntries(parent)
                .Where(entry => Wildcard.Matches(pattern, Path.GetFileName(entry)))
                .Any(entry => Exists(rest == "" ? entry : Path.Combine(entry, rest)));
    }

    private static bool HoldsAnyFile(string folder) =>
        Directory.Exists(folder) && Directory.EnumerateFiles(folder, "*", Everything).Any();
}

/// <summary>"*" stands for any text. Not the system's own matching: that also looks at old 8.3 names.</summary>
public static class Wildcard
{
    public static bool Matches(string pattern, string name) => Regex.IsMatch(
        name, "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
}
