namespace UhbTool.Core;

/// <summary>The installers that are recognised. To teach the tool a new one, add a line here.</summary>
internal static class InstallerRules
{
    /// <param name="File">Pattern for the file name.</param>
    /// <param name="Product">Pattern for the product name or description inside the file.</param>
    public sealed record ProductRule(string Name, string? File, string? Product, string Arguments, bool Interactive = false);

    /// <param name="Markers">Any one is enough. Matched as ASCII and UTF-16.</param>
    /// <param name="Attached">Markers found at the start of the data attached after the program.</param>
    /// <param name="Section">The name of a section that only this engine creates.</param>
    public sealed record EngineRule(
        string Name, string Arguments, string[] Markers, string[]? Attached = null, string? Section = null, bool Guess = false, bool Interactive = false);

    // Only products whose options differ from what their engine suggests.
    public static readonly ProductRule[] Products =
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
    public static readonly EngineRule[] Engines =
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
}
