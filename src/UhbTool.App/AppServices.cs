using System.IO;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Builds the parts of the app, for real use or for demo mode.</summary>
public sealed class AppServices : IDisposable
{
    private const long GiB = 1L << 30;
    private static readonly DiskPlan DemoPlan = new(475 * GiB, 226 * GiB, 249 * GiB);

    private readonly DataFolder _data;
    private readonly DemoHost? _demo;
    private readonly ShrinkDiskAction _disk = new();

    /// <summary>Read in the background at start, because it takes a few seconds.</summary>
    private readonly Task<DeviceInfo> _device;

    public AppServices(bool demo)
    {
        _data = new(demo ? Directory.CreateTempSubdirectory("uhb-demo-").FullName : Path.Combine(AppContext.BaseDirectory, "data"));
        Log = new(_data.Log, _data.Workbook);
        Store = new(_data.Catalog);
        SettingsStore = new(_data.Settings);
        Settings = SettingsStore.Load();
        Catalog = Store.Load();

        IHost host;
        IReadOnlyDictionary<string, IBuiltInAction> actions;
        if (demo)
        {
            host = _demo = new DemoHost { Catalog = Catalog };
            actions = DemoActions(_demo);
            _device = Task.FromResult(new DeviceInfo("DEMO-PC", "DEMO-0001", "Demo Laptop 14"));
            // Something to try the "add new files" button on.
            Directory.CreateDirectory(SetupFolder);
            File.WriteAllText(Path.Combine(SetupFolder, "Campus Viewer 2.4.1 x64.msi"), "");
        }
        else
        {
            host = new WindowsHost();
            actions = RealActions(host);
            _device = Task.Run(DeviceReader.Read);
            OtherUser = SignedInUser.IfOther();
        }
        Inspector = new(host, actions, SetupFolder);
        Engine = new(host, actions, Inspector);
    }

    public bool IsDemo => _demo is not null;
    public string SetupFolder => _data.Setup;
    public string ReportsFolder => _data.Reports;
    public CatalogStore Store { get; }
    public SettingsStore SettingsStore { get; }
    public Settings Settings { get; private set; }
    public DeviceLog Log { get; }
    public TaskInspector Inspector { get; }
    public RunEngine Engine { get; }

    /// <summary>Who is signed in, when the tool runs as someone else.</summary>
    public string? OtherUser { get; }

    public Catalog Catalog
    {
        get;
        private set
        {
            field = value;
            _demo?.Catalog = value;
        }
    }

    public DiskPlan? PlanDisk() => IsDemo ? DemoPlan : _disk.Plan();
    public void RefreshDisk() => _disk.Refresh();

    /// <summary>Installers in setupFiles that no program uses yet, with the name to store for each.</summary>
    public List<(string File, string Pattern)> NewPrograms(Catalog? catalog = null)
    {
        var used = (catalog ?? Catalog).Programs.SelectMany(p => p.Steps).Select(s => s.File);
        try { return SetupFiles.NewPrograms(SetupFolder, used); }
        catch (Exception e) when (IsFileError(e)) { return []; }
    }

    /// <summary>A device whose Windows does not answer is known by its name; that must not hold back the results.</summary>
    public async Task<DeviceInfo> DeviceAsync()
    {
        var first = await Task.WhenAny(_device, Task.Delay(TimeSpan.FromSeconds(10)));
        return first == _device ? await _device : new(Environment.MachineName);
    }

    /// <summary>Installs one program to see what happens.</summary>
    public async Task<TrialResult> TryInstallAsync(ProgramDef program, string path, CancellationToken cancel)
    {
        if (!IsDemo)
        {
            var command = CommandBuilder.Build(program.Steps[0], path, program.Interactive);
            return await new InstallTrial(command, ProgramNames.HintFor(program)).RunAsync(cancel);
        }
        try { await Task.Delay(1500, cancel); }
        catch (OperationCanceledException) { return new(TrialEnd.Stopped); }
        return new(TrialEnd.Finished, VerifyPath: @"C:\Program Files\Demo");
    }

    /// <summary>Adds a finished run to the device log. Returns what went wrong, or null.</summary>
    public Msg? Record(LogEntry entry)
    {
        try { Log.Add(entry); }
        catch (Exception e) when (IsFileError(e)) { return new("log.failed", e.Message); }

        try { SaveWorkbook(Settings.Language); }
        catch (Exception e) when (IsFileError(e)) { return new("log.workbookFailed"); }
        return null;
    }

    public void SaveWorkbook(string language) => Log.SaveWorkbook(language, Catalog.Programs.Select(p => p.Id).ToHashSet());

    /// <summary>Remembers where programs without a verification path were found, so the next device can check them.</summary>
    public void Learn(IEnumerable<TaskResult> results)
    {
        var paths = results.Where(r => r.LearnedPath is not null).ToDictionary(r => r.Program.Id, r => r.LearnedPath!);
        // After a damaged file, only a person may decide what replaces it.
        if (paths.Count == 0 || IsDemo || Store.LoadWarning is not null) return;

        var programs = Catalog.Programs.Select(p =>
            p.Verify.Count == 0 && paths.TryGetValue(p.Id, out var path) ? p with { Verify = [path] } : p);
        // If it cannot be saved now, the next device teaches it again.
        SaveCatalog(Catalog with { Programs = programs.ToList() });
    }

    /// <summary>Returns what went wrong, or null.</summary>
    public string? SaveCatalog(Catalog catalog)
    {
        try { Store.Save(catalog); }
        catch (Exception e) when (IsFileError(e)) { return e.Message; }
        Catalog = catalog;
        return null;
    }

    /// <summary>Uses the settings from now on, even when they cannot be saved. Returns what went wrong, or null.</summary>
    public string? SaveSettings(Settings settings)
    {
        Settings = settings;
        if (SettingsStore.Unreadable) return "settings.json"; // writing now would erase the password in the damaged file
        try { SettingsStore.Save(settings); }
        catch (Exception e) when (IsFileError(e)) { return e.Message; }
        return null;
    }

    /// <summary>Returns what went wrong, or null.</summary>
    public string? SavePassword(string password)
    {
        var before = Settings;
        var problem = SaveSettings(before with { PasswordHash = PasswordHash.Create(password) });
        if (problem is not null) Settings = before;
        return problem;
    }

    /// <summary>Demo files are temporary.</summary>
    public void Dispose()
    {
        if (!IsDemo) return;
        try { Directory.Delete(_data.Root, recursive: true); }
        catch (Exception e) when (IsFileError(e)) { }
    }

    /// <summary>What can go wrong with files on a USB, such as a full disk or a file open in Excel.</summary>
    public static bool IsFileError(Exception e) => e is IOException or UnauthorizedAccessException;

    private Dictionary<string, IBuiltInAction> RealActions(IHost host) => new()
    {
        ["admin-user"] = new AdminUserAction(),
        ["system-settings"] = new SystemSettingsAction(host),
        ["desktop"] = new DesktopAction(),
        ["shrink-disk"] = _disk,
        ["boot-logo"] = new BootLogoAction(host, _data.BootLogo),
    };

    private static Dictionary<string, IBuiltInAction> DemoActions(DemoHost host) => new()
    {
        ["admin-user"] = new DemoAction(host, new("admin.done")),
        ["system-settings"] = new DemoAction(host, new("settings.done")),
        ["desktop"] = new DemoAction(host, new("desktop.done")),
        ["shrink-disk"] = new DemoAction(host, new("disk.done", "D", DiskPlan.Gb(DemoPlan.BackupSize))),
        ["boot-logo"] = new DemoAction(host, new("bootlogo.done"), blocker: new("bootlogo.secureBoot")),
    };
}
