using System.Text.RegularExpressions;

namespace UhbTool.Core;

/// <summary>A program in Windows' own list of programs.</summary>
/// <param name="File">The program's own .exe, when Windows knows it.</param>
/// <param name="Folder">Where it is installed, when Windows knows it.</param>
public sealed record RegisteredProgram(string Key, string Name, string? File = null, string? Folder = null)
{
    /// <summary>A file proves more than a folder, and a folder more than a name.</summary>
    internal int ProofRank => File is not null ? 0 : Folder is not null ? 1 : 2;
}

/// <summary>Works out which newly registered program is the one that was just installed.</summary>
public static partial class ProgramNames
{
    /// <summary>Words that say nothing about which program it is.</summary>
    private static readonly HashSet<string> CommonWords =
    [
        "the", "and", "for", "with", "setup", "installer", "install", "edition", "version", "update", "windows", "win", "bit",
        "program", "software", "tool", "tools", "app", "client", "desktop", "free", "community", "professional", "enterprise", "standard",
        "microsoft", "google", "adobe", "oracle", "apple", "autodesk", "visual", "new",
    ];

    /// <summary>Everything known about the name a program will be registered under.</summary>
    public static string HintFor(ProgramDef program) =>
        string.Join(' ', program.Steps.Select(s => SetupFiles.NameFrom(s.File)).Prepend(program.Name));

    /// <summary>
    /// The new program that fits the hint. When none does, the only new program there is, unless it is a shared component:
    /// remembering a component would make every device that has it look as if the program were installed.
    /// </summary>
    public static (RegisteredProgram Program, bool IsCertain)? Choose(IEnumerable<RegisteredProgram> added, string hint)
    {
        var all = added.ToList();
        if (all.Where(p => AreRelated(p.Name, hint)).OrderBy(p => p.ProofRank).FirstOrDefault() is { } match) return (match, true);
        return all.Where(p => !IsSharedComponent(p.Name)).ToList() is [var only] ? (only, false) : null;
    }

    public static bool AreRelated(string name, string hint)
    {
        if (IsSharedComponent(name) != IsSharedComponent(hint)) return false;
        var wanted = Words(hint).Except(CommonWords).ToList();
        if (wanted.Count == 0) wanted = Words(hint).ToList();
        return Words(name).Intersect(wanted).Any();
    }

    /// <summary>Installed along with other programs, e.g. Visual C++ Redistributable.</summary>
    public static bool IsSharedComponent(string name) => SharedComponent().IsMatch(name);

    private static IEnumerable<string> Words(string text) => Word().Matches(text).Select(m => m.Value.ToLowerInvariant());

    [GeneratedRegex(@"\p{L}{3,}")]
    private static partial Regex Word();

    [GeneratedRegex(@"redistributable|runtime|webview|(^|\s)\.net\b|framework|directx|bonjour|update helper|software update|updater", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SharedComponent();
}
