using System.IO;
using System.Net.Http;
using UhbTool.App.Services;
using UhbTool.Core;
using Xunit.Abstractions;

/// <summary>Downloads installers from their vendors. Runs only where UHB_DOWNLOAD_TESTS=1, on a disposable machine.</summary>
public sealed class DownloadTheoryAttribute : TheoryAttribute
{
    public DownloadTheoryAttribute()
    {
        if (Environment.GetEnvironmentVariable("UHB_DOWNLOAD_TESTS") != "1") Skip = "Downloads and installs programs; set UHB_DOWNLOAD_TESTS=1 on a disposable machine.";
    }
}

public sealed class RealInstallerTests(ITestOutputHelper output) : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(5) };
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb-real").FullName;
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    private async Task<string> Download(string url, string name)
    {
        var path = Path.Combine(_dir, name);
        await using var file = File.Create(path);
        await using var data = await Http.GetStreamAsync(url);
        await data.CopyToAsync(file);
        return path;
    }

    // Saved as x.exe, so only the contents can give the answer.
    [DownloadTheory]
    [InlineData("WiX Burn", "https://www.python.org/ftp/python/3.12.8/python-3.12.8-amd64.exe")]
    [InlineData("WiX Burn", "https://aka.ms/vs/17/release/vc_redist.x64.exe")]
    [InlineData("NSIS", "https://get.videolan.org/vlc/3.0.21/win64/vlc-3.0.21-win64.exe")]
    [InlineData("NSIS", "https://github.com/notepad-plus-plus/notepad-plus-plus/releases/download/v8.7.5/npp.8.7.5.Installer.x64.exe")]
    [InlineData("Inno Setup", "https://code.visualstudio.com/sha/download?build=stable&os=win32-x64-user")]
    [InlineData("Inno Setup", "https://github.com/git-for-windows/git/releases/download/v2.47.1.windows.1/Git-2.47.1-64-bit.exe")]
    [InlineData("Google Chrome", "https://dl.google.com/chrome/install/latest/chrome_installer.exe")]
    [InlineData("Squirrel", "https://central.github.com/deployments/desktop/desktop/latest/win32")]
    [InlineData("InstallBuilder (BitRock)", "https://get.enterprisedb.com/postgresql/postgresql-16.6-1-windows-x64.exe")]
    [InlineData("Qt Installer Framework", "https://download.qt.io/official_releases/online_installers/qt-online-installer-windows-x64-online.exe")]
    [InlineData("WinRAR SFX", "https://www.win-rar.com/fileadmin/winrar-versions/winrar/winrar-x64-701.exe")]
    [InlineData("IExpress", "https://download.microsoft.com/download/1/7/1/1718CCC4-6315-4D8E-9543-8E28A4E18C4C/dxwebsetup.exe")]
    public async Task Recognises(string expected, string url)
    {
        var found = InstallerDetector.Detect(await Download(url, "x.exe"));
        output.WriteLine($"{url}\n  {found}");
        Assert.Equal(expected, found.Type);
    }

    [DownloadTheory]
    [InlineData("7z2408-x64.exe", @"%ProgramFiles%\7-Zip", "https://www.7-zip.org/a/7z2408-x64.exe")]
    [InlineData("npp.exe", @"%ProgramFiles%\Notepad++", "https://github.com/notepad-plus-plus/notepad-plus-plus/releases/download/v8.7.5/npp.8.7.5.Installer.x64.exe")]
    [InlineData("vlc.exe", @"%ProgramFiles%\VideoLAN\VLC", "https://get.videolan.org/vlc/3.0.21/win64/vlc-3.0.21-win64.exe")]
    [InlineData("VSCodeUserSetup-x64.exe", @"%LocalAppData%\Programs\Microsoft VS Code", "https://code.visualstudio.com/sha/download?build=stable&os=win32-x64-user")]
    public async Task Installs_silently_with_the_detected_options(string name, string folder, string url)
    {
        var path = await Download(url, name);
        var found = InstallerDetector.Detect(path);
        var result = await new InstallTrial(CommandBuilder.Build(new() { File = name, Arguments = found.Arguments }, path), demo: false).RunAsync(default);
        output.WriteLine($"{name}: {found}\n  {result}");
        Assert.Equal((0, null, folder), (result.ExitCode, result.Window, result.InstallPath));
    }
}
