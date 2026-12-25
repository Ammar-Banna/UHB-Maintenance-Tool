using System.IO;
using System.Net.Http;
using UhbTool.App.Services;
using UhbTool.Core;
using Xunit.Abstractions;

/// <summary>Treats real installers as unknown new files: add, install, learn the path, then recognise the program as installed.</summary>
public sealed class AnyInstallerTests(ITestOutputHelper output) : IDisposable
{
    private static readonly HttpClient Http = new() { Timeout = TimeSpan.FromMinutes(4) };
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb-any").FullName;
    static AnyInstallerTests() => Http.DefaultRequestHeaders.UserAgent.ParseAdd("Mozilla/5.0 (Windows NT 10.0; Win64; x64)");
    public void Dispose() { try { Directory.Delete(_dir, true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { } }

    [DownloadTheory]
    [InlineData("npp.8.7.5.Installer.x64.exe", "https://github.com/notepad-plus-plus/notepad-plus-plus/releases/download/v8.7.5/npp.8.7.5.Installer.x64.exe")]
    [InlineData("winrar-x64-701.exe", "https://www.win-rar.com/fileadmin/winrar-versions/winrar/winrar-x64-701.exe")]
    [InlineData("webexapp.msi", "https://akamaicdn.webex.com/client/webexapp.msi")]
    [InlineData("pycharm-community-2021.3.1.exe", "https://download.jetbrains.com/python/pycharm-community-2021.3.1.exe")]
    [InlineData("python-3.9.7-amd64.exe", "https://www.python.org/ftp/python/3.9.7/python-3.9.7-amd64.exe")]
    [InlineData("jdk-17_windows-x64_bin.exe", "https://download.oracle.com/java/17/archive/jdk-17_windows-x64_bin.exe")]
    [InlineData("Wireshark-win64-3.6.0.exe", "https://www.wireshark.org/download/win64/all-versions/Wireshark-win64-3.6.0.exe")]
    [InlineData("VirtualBox-7.0.10-158379-Win.exe", "https://download.virtualbox.org/virtualbox/7.0.10/VirtualBox-7.0.10-158379-Win.exe")]
    [InlineData("iTunes64Setup.exe", "https://www.apple.com/itunes/download/win64")]
    [InlineData("ZoomInstaller.exe", "https://zoom.us/client/latest/ZoomInstaller.exe")]
    [InlineData("RStudio-2021.09.1-372.exe", "https://download1.rstudio.org/desktop/windows/RStudio-2021.09.1-372.exe")]
    [InlineData("GoogleDriveSetup.exe", "https://dl.google.com/drive-file-stream/GoogleDriveSetup.exe")]
    public async Task Installs_and_is_recognised_afterwards(string name, string url)
    {
        var path = Path.Combine(_dir, name);
        await using (var target = File.Create(path))
        await using (var source = await Http.GetStreamAsync(url)) await source.CopyToAsync(target);

        Assert.Equal([name], SetupFiles.NotAdded(_dir, []));
        var found = InstallerDetector.Detect(path);
        var title = found.ProductName ?? (name.EndsWith(".msi") ? MsiInfo.ProductName(path) : null) ?? SetupFiles.NameFrom(name);
        var program = new ProgramDef { Id = "new", Name = title, TimeoutMinutes = 5, Steps = [new() { File = SetupFiles.PatternFor(_dir, name), Arguments = found.Arguments }] };
        output.WriteLine($"ADDED {name}: {program.Steps[0].File} | {found.Type} | {found.Arguments} | {title}");

        var first = await RunAsync(program);
        output.WriteLine($"RESULT {name}: {first.Outcome}, {first.Detail.In("en")}, {first.LearnedPath} ({first.Duration.TotalSeconds:0} s)");
        Assert.Equal(Outcome.Succeeded, first.Outcome);
        Assert.NotNull(first.LearnedPath);
        Assert.Equal(Outcome.Skipped, (await RunAsync(program with { Verify = [first.LearnedPath] })).Outcome);
    }

    private async Task<TaskResult> RunAsync(ProgramDef program)
    {
        var host = new WindowsHost();
        var actions = new Dictionary<string, IBuiltInAction>();
        return (await new RunEngine(host, actions, new(host, actions, _dir)).RunAsync([program], new(), _ => { }, new())).Single();
    }
}
