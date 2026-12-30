using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Pretends to install. Touches nothing on the device.</summary>
public sealed class DemoHost : IHost
{
    // One program is already installed, one has no file, one fails and one needs a restart, so that every result can be seen.
    private const string InstalledPath = @"%ProgramFiles%\Google\Chrome\Application\chrome.exe";
    private const string MissingFile = "webexapp.msi", FailingProgram = "notepadpp", RestartProgram = "microsoft-office";

    private readonly HashSet<string> _present = [InstalledPath];

    public TimeSpan Pace { get; } = TimeSpan.FromSeconds(1.5);
    public Catalog Catalog { get; set; } = new();

    public bool FileExists(string path) => !path.EndsWith(MissingFile, StringComparison.OrdinalIgnoreCase);
    public bool IsPresent(string verifyPath) => _present.Contains(verifyPath);
    public Func<NewProgram?> WatchForNewProgram(string hint) => () => null;

    public async Task<int> RunAsync(Command command, CancellationToken cancel)
    {
        await Task.Delay(Pace, cancel);
        var line = command.FileName + command.Arguments;
        var program = Catalog.Programs.FirstOrDefault(p => p.Steps.Any(s => line.Contains(s.WingetId ?? s.File)));
        if (program?.Id == FailingProgram) return 1603;

        _present.UnionWith(program?.Verify ?? []);
        return program?.Id == RestartProgram ? 3010 : 0;
    }

    public async Task ExtractZipAsync(string zip, string destination, CancellationToken cancel)
    {
        await Task.Delay(Pace, cancel);
        _present.UnionWith(Catalog.Programs.Where(p => p.Steps.Any(s => zip.EndsWith(s.File))).SelectMany(p => p.Verify));
    }

    public void CreateDesktopShortcut(string target, string name) { }
    public Task DelayAsync(TimeSpan time, CancellationToken cancel) => Task.Delay(100, cancel);
}
