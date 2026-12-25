using System.Text.RegularExpressions;

namespace UhbTool.Core;

/// <summary>Works with the installers in the setupFiles folder. A "*" in a file name stands for its version.</summary>
public static class SetupFiles
{
    // 8.1.4, 2021.09.1-372, 1.8.0_241. A lone number is not taken as a version: it may be "7z" or "x64".
    private static readonly Regex Version = new(@"\d+(\.\d+)+([_-]\d+)*", RegexOptions.CultureInvariant);
    private static readonly Regex Noise = new(@"(?<![\p{L}])(setup|installer|install|x64|x86|x86_64|amd64|arm64|win|win32|win64|windows|64bit|32bit|64|32|bit|bin|full|offline|online|standalone|enterprise|latest|release)(?![\p{L}])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    public static bool Matches(string pattern, string name) =>
        Regex.IsMatch(name, "^" + Regex.Escape(pattern).Replace("\\*", ".*") + "$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Replaces the version in each part of a path, so that the next version still matches.</summary>
    public static string WithoutVersion(string path)
    {
        var parts = path.Split('\\');
        for (var i = 0; i < parts.Length; i++)
        {
            // Never the extension, and never a last name that would be nothing but "*".
            var extension = i == parts.Length - 1 ? Path.GetExtension(parts[i]) : "";
            if (!CommandBuilder.IsSupported(extension)) extension = "";
            var name = parts[i][..^extension.Length];
            var shorter = Version.Replace(name, "*");
            if (shorter.Any(char.IsLetter) || (i < parts.Length - 1 && shorter.Contains('*'))) parts[i] = shorter + extension;
        }
        return string.Join('\\', parts);
    }

    /// <summary>The path of a step's file. With a "*", the highest version present.</summary>
    public static string Resolve(string folder, string file)
    {
        var path = Path.Combine(folder, file.Replace('\\', Path.DirectorySeparatorChar));
        var name = Path.GetFileName(path);
        if (!name.Contains('*') || Path.GetDirectoryName(path) is not { } parent || !Directory.Exists(parent)) return path;
        return Directory.EnumerateFiles(parent).Where(f => Matches(name, Path.GetFileName(f)))
            .OrderByDescending(f => Path.GetFileName(f), Comparer<string>.Create(CompareVersions)).FirstOrDefault() ?? path;
    }

    /// <summary>Compares numbers by value, so 8.10 comes after 8.9.</summary>
    public static int CompareVersions(string a, string b)
    {
        var (x, y) = (Regex.Matches(a, @"\d+|\D+"), Regex.Matches(b, @"\d+|\D+"));
        for (var i = 0; i < Math.Min(x.Count, y.Count); i++)
        {
            var (p, q) = (x[i].Value, y[i].Value);
            var order = char.IsDigit(p[0]) && char.IsDigit(q[0])
                ? System.Numerics.BigInteger.Parse(p).CompareTo(System.Numerics.BigInteger.Parse(q))
                : string.Compare(p, q, StringComparison.OrdinalIgnoreCase);
            if (order != 0) return order;
        }
        return x.Count.CompareTo(y.Count);
    }

    /// <summary>Installers directly inside the folder that no program uses yet.</summary>
    public static List<string> NotAdded(string folder, IEnumerable<string> used)
    {
        if (!Directory.Exists(folder)) return [];
        var patterns = used.ToList();
        return Directory.EnumerateFiles(folder).Select(f => Path.GetFileName(f)!)
            .Where(f => CommandBuilder.IsSupported(f) && !CommandBuilder.IsZip(f) && !patterns.Any(p => Matches(p, f)))
            .Order(StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>The name to store: without the version, unless that would also match another file.</summary>
    public static string PatternFor(string folder, string file)
    {
        var pattern = WithoutVersion(file);
        return pattern != file && Directory.EnumerateFiles(folder).Count(f => Matches(pattern, Path.GetFileName(f))) == 1 ? pattern : file;
    }

    public static bool ShareWord(string a, string b)
    {
        static IEnumerable<string> Words(string s) => Regex.Matches(s, @"\p{L}{3,}").Select(m => m.Value.ToLowerInvariant());
        return Words(a).Intersect(Words(b)).Any();
    }

    /// <summary>A readable name for an installer that does not state its own.</summary>
    public static string NameFrom(string file)
    {
        var stem = Path.GetFileNameWithoutExtension(file);
        var name = Regex.Replace(Noise.Replace(Version.Replace(stem, " "), " "), @"[\s._-]+", " ").Trim();
        return name.Any(char.IsLetter) ? name : stem;
    }
}
