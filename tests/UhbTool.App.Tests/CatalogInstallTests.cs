using System.Diagnostics;
using System.IO;
using System.Net.Http;
using UhbTool.App.Services;
using UhbTool.Core;
using Xunit.Abstractions;

/// <summary>Installs programs from the default catalogue with its own options, to prove the options and verification paths.</summary>
public sealed class CatalogInstallTests(ITestOutputHelper output) : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(4) };
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb-catalog").FullName;
    static CatalogInstallTests() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    [DownloadTheory]
    [InlineData("firefox", "https://download.mozilla.org/?product=firefox-stub&os=win&lang=en-US")]
    [InlineData("google-chrome", "https://dl.google.com/chrome/install/latest/chrome_installer.exe")]
    [InlineData("google-drive", "https://dl.google.com/drive-file-stream/GoogleDriveSetup.exe")]
    [InlineData("dropbox", "https://www.dropbox.com/download?plat=win&full=1")]
    [InlineData("python", "https://www.python.org/ftp/python/3.9.7/python-3.9.7-amd64.exe")]
    [InlineData("r", "https://cran.r-project.org/bin/windows/base/old/4.1.2/R-4.1.2-win.exe")]
    [InlineData("rstudio", "https://download1.rstudio.org/desktop/windows/RStudio-2021.09.1-372.exe")]
    [InlineData("java-jdk-17", "https://download.oracle.com/java/17/archive/jdk-17_windows-x64_bin.exe")]
    [InlineData("pycharm", "https://download.jetbrains.com/python/pycharm-community-2021.3.1.exe")]
    [InlineData("virtualbox", "https://download.virtualbox.org/virtualbox/7.0.10/VirtualBox-7.0.10-158379-Win.exe")]
    [InlineData("wireshark", "https://www.wireshark.org/download/win64/all-versions/Wireshark-win64-3.6.0.exe")]
    [InlineData("weka", "https://downloads.sourceforge.net/project/weka/weka-3-8/3.8.6/weka-3-8-6-azul-zulu-windows.exe")]
    [InlineData("dev-cpp", "https://downloads.sourceforge.net/project/orwelldevcpp/Setup%20Releases/Dev-Cpp%205.11%20TDM-GCC%204.9.2%20Setup.exe")]
    [InlineData("zoom", "https://zoom.us/client/latest/ZoomInstaller.exe")]
    [InlineData("mysql", "https://cdn.mysql.com/archives/mysql-installer/mysql-installer-web-community-8.0.26.0.msi")]
    [InlineData("webex", "https://akamaicdn.webex.com/client/webexapp.msi")]
    [InlineData("acrobat-reader", "https://ardownload2.adobe.com/pub/adobe/reader/win/AcrobatDC/1902120058/AcroRdrDC1902120058_en_US.exe")]
    [InlineData("itunes", "https://www.apple.com/itunes/download/win64")]
    [InlineData("tableau-public", "https://downloads.tableau.com/public/TableauPublicDesktop-64bit-2023-2-0.exe")]
    [InlineData("azure-data-studio", "https://aka.ms/ssmsfullsetup")]
    [InlineData("winrar", "https://www.win-rar.com/fileadmin/winrar-versions/winrar/winrar-x64-701.exe")]
    [InlineData("notepadpp", "https://github.com/notepad-plus-plus/notepad-plus-plus/releases/download/v8.1.4/npp.8.1.4.Installer.x64.exe")]
    public async Task Installs_and_verifies(string id, string url)
    {
        var program = CatalogStore.Default().Programs.Single(p => p.Id == id) with { TimeoutMinutes = 5 };
        var file = Path.Combine(_dir, program.Steps[0].File);
        await using (var target = File.Create(file))
        await using (var source = await Http.GetStreamAsync(url)) await source.CopyToAsync(target);

        var host = new WindowsHost();
        var actions = new Dictionary<string, IBuiltInAction>();
        var watch = Stopwatch.StartNew();
        var result = (await new RunEngine(host, actions, new(host, actions, _dir)).RunAsync([program], new(), _ => { }, new())).Single();
        output.WriteLine($"RESULT {id}: {result.Outcome}, {result.Detail.In("en")} ({watch.Elapsed.TotalSeconds:0} s, {new FileInfo(file).Length >> 20} MB)");

        // Shows the right path when the catalogue has the wrong one.
        if (result.Outcome is not (Outcome.Succeeded or Outcome.Skipped))
            foreach (var path in program.Verify.Select(v => Path.GetFileName(v)).Distinct().SelectMany(Find)) output.WriteLine($"FOUND {id}: {path}");
        Assert.True(result.Outcome is Outcome.Succeeded or Outcome.Skipped);
    }

    private static IEnumerable<string> Find(string name) =>
        new[] { "ProgramFiles", "ProgramFiles(x86)", "LocalAppData", "AppData" }.Select(Environment.GetEnvironmentVariable).OfType<string>()
            .SelectMany(root => Directory.EnumerateFileSystemEntries(root, name + "*", new EnumerationOptions { RecurseSubdirectories = true, IgnoreInaccessible = true, MaxRecursionDepth = 6 })).Take(6);
}
