using System.Text.RegularExpressions;

namespace UhbTool.Core;

/// <summary>Works with the installers in the setupFiles folder. A "*" in a file name stands for its version.</summary>
public static partial class SetupFiles
{
    /// <summary>The path of a step's file. With a "*", the highest version present.</summary>
    public static string Resolve(string folder, string file)
    {
        var path = Path.Combine(folder, file.Replace('\\', Path.DirectorySeparatorChar));
        var name = Path.GetFileName(path);
        if (!name.Contains('*') || Path.GetDirectoryName(path) is not { } parent || !Directory.Exists(parent)) return path;

        return Directory.EnumerateFiles(parent)
            .Where(f => Wildcard.Matches(name, Path.GetFileName(f)))
            .OrderByDescending(f => Path.GetFileName(f), VersionOrder.Instance)
            .FirstOrDefault() ?? path;
    }

    /// <summary>Installers directly inside the folder that no program uses yet.</summary>
    public static List<string> NotAdded(string folder, IEnumerable<string> used)
    {
        if (!Directory.Exists(folder)) return [];
        var patterns = used.ToList();
        return Directory.EnumerateFiles(folder)
            .Select(f => Path.GetFileName(f))
            .Where(f => CommandBuilder.IsSupported(f) && !CommandBuilder.IsZip(f))
            .Where(f => !patterns.Any(p => Wildcard.Matches(p, f)))
            .Order(StringComparer.OrdinalIgnoreCase)
            .ToList();
    }

    /// <summary>The files in <see cref="NotAdded"/> with the name to store for each. Several versions of one program count once.</summary>
    public static List<(string File, string Pattern)> NewPrograms(string folder, IEnumerable<string> used)
    {
        var found = new List<(string File, string Pattern)>();
        foreach (var file in NotAdded(folder, used))
            if (!found.Any(f => Wildcard.Matches(f.Pattern, file))) found.Add((file, PatternFor(folder, file)));
        return found;
    }

    /// <summary>Copies an installer into the folder. An interrupted copy leaves nothing behind.</summary>
    public static void CopyIn(string source, string folder)
    {
        var target = Path.Combine(folder, Path.GetFileName(source));
        var partial = target + ".part";
        try
        {
            File.Copy(source, partial, overwrite: true);
            File.Move(partial, target);
        }
        finally
        {
            File.Delete(partial);
        }
    }

    /// <summary>
    /// The name to store: without the version, so that newer files are found. Another main version, such as Java 8 beside
    /// Java 17, is a program of its own; then the name is kept as it is.
    /// </summary>
    public static string PatternFor(string folder, string file)
    {
        var pattern = WithoutVersion(file);
        if (pattern == file) return file;
        var similar = Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)).Where(f => Wildcard.Matches(pattern, f));
        return similar.All(f => MainVersion(f) == MainVersion(file)) ? pattern : file;
    }

    /// <summary>Replaces the version in each part of a path, so that the next version still matches.</summary>
    public static string WithoutVersion(string path)
    {
        var parts = path.Split('\\');
        for (var i = 0; i < parts.Length; i++)
        {
            var isLast = i == parts.Length - 1;
            var extension = isLast && CommandBuilder.IsSupported(parts[i]) ? Path.GetExtension(parts[i]) : "";
            var name = Version().Replace(parts[i][..^extension.Length], "*");
            // The last name must not become nothing but "*": that would match everything.
            if (name.Any(char.IsLetter) || (!isLast && name.Contains('*'))) parts[i] = name + extension;
        }
        return string.Join('\\', parts);
    }

    /// <summary>A readable name for an installer that does not state its own.</summary>
    public static string NameFrom(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file);
        var words = Noise().Replace(Version().Replace(stem, " "), " ");
        var name = Separators().Replace(words, " ").Trim();
        return name.Any(char.IsLetter) ? name : stem;
    }

    private static string MainVersion(string file) => Version().Match(file).Value.Split('.')[0];

    /// <summary>8.1.4, 2021.09.1-372, 1.8.0_241. A lone number is not taken as a version: it may be "7z" or "x64".</summary>
    [GeneratedRegex(@"\d+(\.\d+)+([_-]\d+)*", RegexOptions.CultureInvariant)]
    private static partial Regex Version();

    [GeneratedRegex(
        @"(?<!\p{L})(setup|installer|install|x64|x86|x86_64|amd64|arm64|win|win32|win64|windows|64bit|32bit|64|32|bit|bin|full|offline|online|standalone|enterprise|latest|release)(?!\p{L})",
        RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Noise();

    [GeneratedRegex(@"[\s._-]+")]
    private static partial Regex Separators();
}
