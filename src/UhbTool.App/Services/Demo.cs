using System.IO;
using UhbTool.Core;

namespace UhbTool.App.Services;

/// <summary>Pretends to install. Touches nothing on the device.</summary>
public sealed class DemoHost : IHost
{
    private readonly HashSet<string> _present = [@"%ProgramFiles%\Google\Chrome\Application\chrome.exe"];
    public TimeSpan Pace { get; set; } = TimeSpan.FromSeconds(1.5);

    public bool FileExists(string path) => !path.EndsWith("webexapp.msi", StringComparison.OrdinalIgnoreCase);
    public bool IsPresent(string verifyPath) => _present.Contains(verifyPath);
    public Func<string?> WatchForNewProgram(string name) => () => null;
    public Catalog Catalog { get; set; } = new();

    public async Task<int> RunAsync(Command command, CancellationToken cancel)
    {
        await Task.Delay(Pace, cancel);
        var program = Catalog.Programs.FirstOrDefault(p => p.Steps.Any(s => (command.FileName + command.Arguments).Contains(s.WingetId ?? s.File)));
        if (program is null) return 0;
        if (program.Id is "notepadpp") return 1603;
        _present.UnionWith(program.Verify);
        return program.Id is "microsoft-office" ? 3010 : 0;
    }

    public async Task ExtractZipAsync(string zip, string destination, CancellationToken cancel)
    {
        await Task.Delay(Pace, cancel);
        _present.UnionWith(Catalog.Programs.Where(p => p.Steps.Any(s => zip.EndsWith(s.File))).SelectMany(p => p.Verify));
    }

    public void CreateDesktopShortcut(string target, string name) { }
    public Task DelayAsync(TimeSpan time, CancellationToken cancel) => Task.Delay(100, cancel);
}

public sealed class DemoAction(DemoHost host, Msg done, Msg? blocker = null) : IBuiltInAction
{
    private bool _done;
    public bool IsDone() => _done;
    public Msg? Blocker() => blocker;

    public async Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel)
    {
        await Task.Delay(host.Pace, cancel);
        _done = true;
        return new(true, done);
    }
}
