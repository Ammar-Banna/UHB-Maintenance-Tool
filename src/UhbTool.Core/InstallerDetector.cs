using System.IO.Compression;
using System.Reflection.PortableExecutable;
using System.Text;
using System.Text.RegularExpressions;
using System.Xml.Linq;

namespace UhbTool.Core;

/// <summary>How sure the match is: an exact product, a recognised engine, or a guess worth trying.</summary>
public enum Certainty { Unknown, Guess, Engine, Product }

/// <param name="Type">The product or engine recognised, e.g. "Inno Setup".</param>
/// <param name="Interactive">There is no silent mode; a person must finish the setup.</param>
public sealed record Detection(Certainty Certainty, string Type = "", string Arguments = "", bool Interactive = false, string? ProductName = null, string? Verify = null);

/// <summary>Identifies an installer from its contents, without running it.</summary>
public static class InstallerDetector
{
    /// <param name="File">Pattern for the file name.</param>
    /// <param name="Product">Pattern for the product name or description inside the file.</param>
    private sealed record ProductRule(string Name, string? File, string? Product, string Arguments, bool Interactive = false);

    /// <param name="Markers">Any one is enough. Matched as ASCII and UTF-16.</param>
    /// <param name="Attached">Markers found at the start of the data attached after the program.</param>
    private sealed record EngineRule(string Name, string Arguments, string[] Markers, string[]? Attached = null, string? Section = null, bool Guess = false, bool Interactive = false);

    // Only products whose options differ from what their engine suggests.
    private static readonly ProductRule[] Products =
    [
        // Browsers
        new("Firefox (online installer)", @"^firefox installer", null, "", Interactive: true),
        new("Mozilla", @"^(firefox|thunderbird) setup", null, "/S"),
        new("Google Chrome", @"^(chrome(standalone)?setup|googlechrome|googleupdatesetup)", @"^google (chrome )?(installer|update)", "/silent /install"),
        new("Microsoft Edge / WebView2", @"^microsoftedge(setup|webview)", @"^microsoft edge (update|webview2)", "/silent /install"),
        new("Brave", @"^bravebrowser", @"^bravesoftware update", "/silent /install"),
        new("Opera", @"^opera.*setup", @"^opera( gx)? installer", "--silent --allusers=1 --launchopera=0 --setdefaultbrowser=0"),
        new("Vivaldi", @"^vivaldi\.", @"^vivaldi installer", "--vivaldi-silent --do-not-launch-chrome --system-level"),

        // Microsoft
        new("Microsoft Office", @"^officesetup", null, "", Interactive: true),
        new("Office Deployment Tool", @"^officedeploymenttool", null, "/quiet /extract:C:\\ODT"),
        new("Microsoft Teams", @"^teamsbootstrapper", null, "-p"),
        new("Microsoft OneDrive", @"^onedrivesetup", null, "/silent /allusers"),
        new("Visual Studio", @"^(vs_(community|professional|enterprise|buildtools)|visualstudiosetup)", null, "--quiet --wait --norestart"),
        new("Visual Studio Code", @"^vscode(user)?setup", null, "/VERYSILENT /NORESTART /MERGETASKS=!runcode"),
        new("SQL Server Express", @"^sql(server)?20\d\d-ssei-expr", null, "/Q /ACTION=Install /IACCEPTSQLSERVERLICENSETERMS"),
        new("SQL Server Management Studio", @"^ssms-setup", null, "/install /quiet /norestart"),
        new("Power BI Desktop", @"^pbidesktopsetup", null, "-quiet -norestart ACCEPT_EULA=1"),
        new("Power Automate Desktop", @"^setup\.microsoft\.powerautomate", null, "-Silent -Install -ACCEPTEULA"),
        new(".NET Framework", @"^(ndp\d+|dotnetfx)", null, "/q /norestart"),
        new("Visual C++ Redistributable", @"^vc_?redist", null, "/q /norestart"),
        new("DirectX", @"^dxwebsetup", null, "/Q"),

        // Adobe, Apple, Google, Autodesk
        new("Adobe Acrobat Reader", @"^acrordr(dc)?\d*", null, "/sAll /rs /rps /msi EULA_ACCEPT=YES"),
        new("Google Drive", @"^googledrivesetup", @"^google drive", "--silent --desktop_shortcut"),
        new("Apple iTunes", @"^itunes(64)?setup", null, "/quiet /norestart"),

        // Development
        new("Python", @"^python-\d.*\.exe", null, "/quiet InstallAllUsers=1 PrependPath=1"),
        new("Anaconda / Miniconda", @"^(ana|mini)conda\d", null, "/InstallationType=AllUsers /RegisterPython=1 /S"),
        new("Java", @"^(jdk|jre)-.*\.exe|^javasetup", @"^java(\(tm\))? (platform|se)", "/s"),
        new("Git", @"^git-\d", null, "/VERYSILENT /NORESTART /NOCANCEL /SP-"),
        new("Docker Desktop", @"^docker desktop installer", null, "install --quiet --accept-license"),
        new("Visual Paradigm", @"^visual_paradigm", null, "-q -dir \"C:\\Program Files\\VisualParadigm\""),

        // Virtual machines and networking
        new("VMware", @"^vmware-(workstation|player)", null, "/s /v\"/qn EULAS_AGREED=1 REBOOT=ReallySuppress\""),
        new("Oracle VirtualBox", @"^virtualbox-", null, "--silent --ignore-reboot"),
        new("Citrix Workspace", @"^citrixworkspaceapp", null, "/silent /noreboot"),
        new("FortiClient", @"^forticlient", null, "/quiet /norestart"),
        new("Npcap (free edition)", @"^npcap-", null, "", Interactive: true),

        // Everyday programs
        new("7-Zip", @"^7z\d+.*\.exe", null, "/S"),
        new("WinRAR", @"^(winrar|wrar)-?x?\d", null, "/S"),
        new("Zoom", @"^zoominstaller", null, "/quiet /norestart"),
        new("Dropbox", @"^dropbox.*installer", null, "/S"),
        new("AnyDesk", @"^anydesk", null, "--install \"C:\\Program Files (x86)\\AnyDesk\" --start-with-win --create-desktop-icon --silent"),
        new("Spotify", @"^spotify.*setup", null, "/silent"),
        new("Discord", @"^discordsetup", null, "-s"),
        new("Tableau", @"^tableau(public|desktop|reader)", null, "/quiet /norestart ACCEPTEULA=1"),
        new("Avast / AVG", @"^(avast|avg)_.*setup", null, "/silent"),

        // Drivers
        new("NVIDIA driver", @"^\d{3}\.\d\d-(desktop|notebook)", @"^nvidia package launcher", "-s -noreboot"),
        new("Dell Update Package", null, @"^dell (update package|.*dup)", "/s"),
        new("HP SoftPaq", @"^sp\d{5,6}\.exe", null, "/s"),
    ];

    // Order matters: engines built on top of another come before it.
    private static readonly EngineRule[] Engines =
    [
        new("WiX Burn", "/quiet /norestart", ["WixBundleManifest"], Section: ".wixburn"),
        new("Inno Setup", "/VERYSILENT /SUPPRESSMSGBOXES /NORESTART /SP-", ["Inno Setup Setup Data (", "JR.Inno.Setup", "This installation was built with Inno Setup"], ["Inno Setup Setup Data ("]),
        new("NSIS", "/S", ["Nullsoft.NSIS.exehead", "Nullsoft Install System", "NSIS Error"], ["NullsoftInst"]),
        new("Velopack", "--silent", ["Velopack"]),
        new("Squirrel", "--silent", ["SquirrelTemp", "SquirrelSetup"]),
        new("Advanced Installer", "/exenoui /qn /norestart", ["Advanced Installer", "Caphyon"], ["ADVINSTSFX"]),
        new("InstallAware", "/s", ["InstallAware"]),
        new("InstallShield", "/s /v\"/qn /norestart\"", ["InstallShield"], ["ISSetupStream", "InstallShield"]),
        new("InstallAnywhere", "-i silent", ["InstallAnywhere", "Zero G Software"]),
        new("install4j", "-q -overwrite", ["install4j", "i4jruntime", "exe4jlib"]),
        new("InstallBuilder (BitRock)", "--mode unattended --unattendedmodeui none", ["BitRock", "InstallBuilder"]),
        new("Qt Installer Framework", "install --accept-licenses --default-answer --confirm-command", ["Qt Installer Framework", "QInstaller::"]),
        new("Setup Factory", "/S", ["Setup Factory"]),
        new("Wise", "/s", ["Wise Installation", "WiseMain", "Wise Solutions"]),
        new("InstallMate (Tarma)", "/q", ["Tarma Installer", "Tarma InstallMate", "TarmaInstaller"], Guess: true),
        new("Smart Install Maker", "/s", ["Smart Install Maker"], Guess: true),
        new("Actual Installer", "/S", ["Actual Installer"], Guess: true),
        new("CreateInstall", "-silent", ["CreateInstall"], Guess: true),
        new("DeployMaster", "/silent", ["DeployMaster"], Guess: true),
        new("SetupBuilder", "/s", ["SetupBuilder", "Lindersoft"], Guess: true),
        new("Ghost Installer", "-s", ["Ghost Installer", "GInstaller"], Guess: true),
        new("Paquet Builder", "/s", ["Paquet Builder"], Guess: true),
        new("dotNetInstaller", "/q", ["dotNetInstaller"], Guess: true),
        new("ClickOnce", "", ["ClickOnce Bootstrapper", "dfshim.dll"], Interactive: true),
        new("Microsoft self-extracting update", "/quiet /norestart", ["sfxcab.exe", "SFXCAB.EXE", "Self-Extracting Cabinet"]),
        new("IExpress", "/Q", ["wextract.pdb", "WEXTRACT.EXE"]),
        new("WinRAR SFX", "/s", ["WinRAR SFX", "WINRAR.SFX", "sfxrar"], Guess: true),
        new("7-Zip SFX", "-y", ["7zS.sfx", "7zSD.sfx", "7-Zip SFX", "7z SFX"], [";!@Install@!UTF-8!"], Guess: true),
    ];

    /// <summary>Options worth trying by hand when an installer is not recognised.</summary>
    public static IReadOnlyList<(string Type, string Arguments)> CommonOptions { get; } =
    [
        .. Engines.Where(e => e.Arguments != "").Select(e => (e.Name, e.Arguments)),
        ("InstallShield (InstallScript)", "/s /f1\"C:\\setup.iss\""),
        ("MSI", "/qn /norestart"),
    ];

    private const int ProgramLimit = 64 << 20, AttachedLimit = 1 << 20;

    public static Detection Detect(string path)
    {
        var name = Path.GetFileName(path);
        return Path.GetExtension(path).ToLowerInvariant() switch
        {
            ".msi" => new(Certainty.Engine, "MSI", "/qn /norestart"),
            ".msp" => new(Certainty.Engine, "MSI patch", "/qn /norestart"),
            ".msu" => new(Certainty.Engine, "Windows Update", "/quiet /norestart"),
            ".reg" => new(Certainty.Engine, "Registry file"),
            ".msix" or ".appx" or ".msixbundle" or ".appxbundle" => DetectPackage(path),
            ".exe" => DetectProgram(path, name),
            _ => new(Certainty.Unknown),
        };
    }

    private static Detection DetectPackage(string path)
    {
        using var zip = ZipFile.OpenRead(path);
        var manifest = zip.GetEntry("AppxManifest.xml") ?? zip.GetEntry("AppxMetadata/AppxBundleManifest.xml");
        if (manifest is null) return new(Certainty.Unknown);
        using var stream = manifest.Open();
        var identity = XDocument.Load(stream).Root?.Elements().FirstOrDefault(e => e.Name.LocalName == "Identity")?.Attribute("Name")?.Value;
        return new(Certainty.Engine, "MSIX / AppX", ProductName: identity, Verify: identity is null ? null : "appx:" + identity);
    }

    private static Detection DetectProgram(string path, string fileName)
    {
        using var file = File.OpenRead(path);
        if (ReadProgram(file) is not var (program, attached, sections)) return new(Certainty.Unknown);
        var productName = VersionString(program, "ProductName");
        var described = new[] { productName, VersionString(program, "FileDescription") }.OfType<string>().ToList();
        // Some installers name the tool that built them instead of the program inside.
        if (productName is not null && Regex.IsMatch(productName, "operating system|updater?|^setup|installer$", RegexOptions.IgnoreCase)) productName = null;

        static bool Matches(string? pattern, string text) => pattern is not null && Regex.IsMatch(text, pattern, RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        if (Products.FirstOrDefault(p => Matches(p.File, fileName) || described.Any(d => Matches(p.Product, d))) is { } product)
            return new(Certainty.Product, product.Name, product.Arguments, product.Interactive, productName ?? product.Name);

        if (Engines.FirstOrDefault(e =>
                (e.Section is not null && sections.Contains(e.Section))
                || e.Markers.Any(m => Contains(program, m))
                || (e.Attached?.Any(m => Contains(attached, m)) ?? false)) is { } engine)
            return new(engine.Guess ? Certainty.Guess : Certainty.Engine, engine.Name, engine.Arguments, engine.Interactive, productName);

        return new(Certainty.Unknown, ProductName: productName);
    }

    /// <summary>Splits an .exe into the program itself and the start of whatever is attached after it.</summary>
    private static (byte[] Program, byte[] Attached, List<string> Sections)? ReadProgram(FileStream file)
    {
        try
        {
            var headers = new PEHeaders(file);
            var end = headers.SectionHeaders.Max(s => (long)s.PointerToRawData + s.SizeOfRawData);
            return (Read(0, Math.Min(end, ProgramLimit)), Read(end, AttachedLimit), headers.SectionHeaders.Select(s => s.Name).ToList());
        }
        catch (Exception e) when (e is BadImageFormatException or InvalidOperationException) { return null; }

        byte[] Read(long start, long length)
        {
            var buffer = new byte[Math.Clamp(file.Length - start, 0, length)];
            file.Position = Math.Min(start, file.Length);
            file.ReadExactly(buffer);
            return buffer;
        }
    }

    private static bool Contains(byte[] data, string text) =>
        data.AsSpan().IndexOf(Encoding.ASCII.GetBytes(text)) >= 0 || data.AsSpan().IndexOf(Encoding.Unicode.GetBytes(text)) >= 0;

    /// <summary>Reads a value from the file's version details, which are stored as UTF-16 "key, padding, value".</summary>
    private static string? VersionString(byte[] data, string key)
    {
        var name = Encoding.Unicode.GetBytes(key + "\0");
        for (var from = 0; data.AsSpan(from).IndexOf(name) is >= 0 and var found; from += found + name.Length)
            if (ValueAt(data, from + found + name.Length) is { } value) return value;
        return null;
    }

    private static string? ValueAt(byte[] data, int at)
    {
        while (at + 1 < data.Length && data[at] == 0 && data[at + 1] == 0 && at % 4 != 0) at += 2;
        var value = new StringBuilder();
        for (; at + 1 < data.Length && value.Length < 200; at += 2)
        {
            var c = (char)(data[at] | data[at + 1] << 8);
            if (c == 0) break;
            value.Append(c);
        }
        var text = value.ToString().Trim();
        // The same words also appear in program code, followed by registry paths or format strings.
        return text.Length == 0 || text.Any(c => char.IsControl(c) || c is '\\' or '%' or '{') ? null : text;
    }
}
