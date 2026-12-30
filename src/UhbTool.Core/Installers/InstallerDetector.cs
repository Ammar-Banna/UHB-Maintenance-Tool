using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace UhbTool.Core;

/// <summary>How sure the match is: an exact product, a recognised engine, or a guess worth trying.</summary>
public enum Certainty { Unknown, Guess, Engine, Product }

/// <param name="Type">The product or engine recognised, e.g. "Inno Setup".</param>
/// <param name="Interactive">There is no silent mode; a person must finish the setup.</param>
public sealed record Detection(
    Certainty Certainty, string Type = "", string Arguments = "", bool Interactive = false, string? ProductName = null, string? Verify = null);

/// <summary>Identifies an installer from its contents, without running it.</summary>
public static partial class InstallerDetector
{
    /// <summary>Options worth trying by hand when an installer is not recognised.</summary>
    public static IReadOnlyList<(string Type, string Arguments)> CommonOptions { get; } =
    [
        .. InstallerRules.Engines.Where(e => e.Arguments != "").Select(e => (e.Name, e.Arguments)),
        ("InstallShield (InstallScript)", "/s /f1\"C:\\setup.iss\""),
        ("MSI", "/qn /norestart"),
    ];

    public static Detection Detect(string path) => Path.GetExtension(path).ToLowerInvariant() switch
    {
        ".exe" => DetectProgram(path),
        ".msi" => new(Certainty.Engine, "MSI", "/qn /norestart"),
        ".msp" => new(Certainty.Engine, "MSI patch", "/qn /norestart"),
        ".msu" => new(Certainty.Engine, "Windows Update", "/quiet /norestart"),
        ".reg" => new(Certainty.Engine, "Registry file"),
        ".msix" or ".appx" or ".msixbundle" or ".appxbundle" => DetectStorePackage(path),
        _ => new(Certainty.Unknown),
    };

    private static Detection DetectProgram(string path)
    {
        if (ExecutableFile.Read(path) is not { } file) return new(Certainty.Unknown);
        var productName = file.VersionDetail("ProductName");
        var descriptions = new[] { productName, file.VersionDetail("FileDescription") }.OfType<string>().ToList();
        if (productName is not null && NamesTheInstaller().IsMatch(productName)) productName = null;

        var product = InstallerRules.Products.FirstOrDefault(rule =>
            Matches(rule.File, Path.GetFileName(path)) || descriptions.Any(d => Matches(rule.Product, d)));
        if (product is not null)
            return new(Certainty.Product, product.Name, product.Arguments, product.Interactive, productName ?? product.Name);

        var engine = InstallerRules.Engines.FirstOrDefault(rule =>
            (rule.Section is not null && file.Sections.Contains(rule.Section))
            || rule.Markers.Any(file.ProgramContains)
            || (rule.Attached?.Any(file.AttachedContains) ?? false));
        if (engine is not null)
            return new(engine.Guess ? Certainty.Guess : Certainty.Engine, engine.Name, engine.Arguments, engine.Interactive, productName);

        return new(Certainty.Unknown, ProductName: productName);
    }

    private static Detection DetectStorePackage(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var manifest = zip.GetEntry("AppxManifest.xml") ?? zip.GetEntry("AppxMetadata/AppxBundleManifest.xml");
        if (manifest is null) return new(Certainty.Unknown);

        using var stream = manifest.Open();
        var identity = XDocument.Load(stream).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "Identity")?.Attribute("Name")?.Value;
        return new(Certainty.Engine, "MSIX / AppX", ProductName: identity, Verify: identity is null ? null : "appx:" + identity);
    }

    private static bool Matches(string? pattern, string text) =>
        pattern is not null && Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

    /// <summary>Some installers name the tool that built them instead of the program inside.</summary>
    [GeneratedRegex("operating system|updater?|^setup|installer$", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex NamesTheInstaller();
}
