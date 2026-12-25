using System.IO;
using UhbTool.App.Services;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Builds the parts of the app, for real use or for demo mode.</summary>
public sealed class AppServices
{
    private readonly ShrinkDiskAction? _disk;
    private readonly DemoHost? _demo;
    private Catalog _catalog;

    public bool IsDemo => _demo is not null;
    public CatalogStore Store { get; }
    public SettingsStore SettingsStore { get; }
    public Settings Settings { get; set; }
    public TaskInspector Inspector { get; }
    public RunEngine Engine { get; }
    public string SetupFolder { get; }
    /// <summary>Who is signed in, when the tool runs as someone else.</summary>
    public string? OtherUser { get; }
    public string ReportsFolder { get; }
    public DeviceLog Log { get; }
    /// <summary>Read in the background at start, because it takes a few seconds.</summary>
    private readonly Task<DeviceInfo> _device;

    public Catalog Catalog
    {
        get => _catalog;
        set { _catalog = value; if (_demo is not null) _demo.Catalog = value; }
    }

    public AppServices(bool demo)
    {
        var data = demo ? Directory.CreateTempSubdirectory("uhb-demo-").FullName : Path.Combine(AppContext.BaseDirectory, "data");
        SetupFolder = Path.Combine(data, "setupFiles");
        ReportsFolder = Path.Combine(data, "reports");
        Log = new(Path.Combine(data, "devices.jsonl"), Path.Combine(data, "devices.xlsx"));
        _device = demo ? Task.FromResult(new DeviceInfo("DEMO-PC", "DEMO-0001", "Demo Laptop 14")) : Task.Run(DeviceReader.Read);
        Store = new(Path.Combine(data, "catalog.json"));
        SettingsStore = new(Path.Combine(data, "settings.json"));
        Settings = SettingsStore.Load();
        _catalog = Store.Load();
        // Something to try the "add new files" button on.
        if (demo) File.WriteAllText(Path.Combine(Directory.CreateDirectory(SetupFolder).FullName, "Campus Viewer 2.4.1 x64.msi"), "");

        IHost host;
        Dictionary<string, IBuiltInAction> actions;
        if (demo)
        {
            host = _demo = new DemoHost { Catalog = _catalog };
            actions = new()
            {
                ["admin-user"] = new DemoAction(_demo, new("admin.done")),
                ["system-settings"] = new DemoAction(_demo, new("settings.done")),
                ["desktop"] = new DemoAction(_demo, new("desktop.done")),
                ["shrink-disk"] = new DemoAction(_demo, new("disk.done", "D", DemoPlan.Gb)),
                ["boot-logo"] = new DemoAction(_demo, new("bootlogo.done"), new("bootlogo.secureBoot")),
            };
        }
        else
        {
            host = new WindowsHost();
            _disk = new ShrinkDiskAction();
            actions = new()
            {
                ["admin-user"] = new AdminUserAction(),
                ["system-settings"] = new SystemSettingsAction(host),
                ["desktop"] = new DesktopAction(),
                ["shrink-disk"] = _disk,
                ["boot-logo"] = new BootLogoAction(host, Path.Combine(data, "bootLogo")),
            };
        }
        OtherUser = demo ? null : Desktop.OtherSignedInUser();
        Inspector = new(host, actions, SetupFolder);
        Engine = new(host, actions, Inspector);
    }

    private static class DemoPlan
    {
        private const long GiB = 1L << 30;
        public static readonly DiskPlan Plan = new(475 * GiB, 226 * GiB, 249 * GiB);
        public static long Gb => DiskPlan.Gb(Plan.BackupSize);
    }

    /// <summary>Installers in setupFiles that no program uses yet.</summary>
    public List<string> NewFiles(IEnumerable<string>? used = null)
    {
        try { return SetupFiles.NotAdded(SetupFolder, used ?? Catalog.Programs.SelectMany(p => p.Steps).Select(s => s.File)); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    /// <summary>A device whose Windows does not answer is known by its name; that must not hold back the results.</summary>
    public async Task<DeviceInfo> DeviceAsync() =>
        await Task.WhenAny(_device, Task.Delay(TimeSpan.FromSeconds(10))) == _device ? await _device : new(Environment.MachineName);

    /// <summary>Adds a finished run to the device log. Returns what went wrong, or null.</summary>
    public Msg? Record(Report report, DeviceInfo device, GroupDef group)
    {
        try
        {
            Log.Add(new()
            {
                Device = device.Name, Serial = device.Serial, Model = device.Model, Group = group.Name, GroupAr = group.NameAr, Technician = report.Technician,
                Finished = report.Finished, Minutes = report.Results.Sum(r => r.Duration.TotalMinutes), Report = report.FileName,
                Tasks = report.Results.Select(r => new LoggedTask(r.Program.Id, r.Program.Name, r.Program.NameAr, r.Outcome)).ToList(),
            });
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new("log.failed", e.Message); }
        try { Log.SaveWorkbook(Settings.Language); return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return new("log.workbookFailed"); }
    }

    /// <summary>Remembers where programs without a verification path were found, so the next device can check them.</summary>
    public void Learn(IEnumerable<TaskResult> results)
    {
        var paths = results.Where(r => r.LearnedPath is not null).ToDictionary(r => r.Program.Id, r => r.LearnedPath!);
        // After a damaged file, only a person may decide what replaces it.
        if (paths.Count == 0 || IsDemo || Store.LoadWarning is not null) return;
        var catalog = Catalog with { Programs = Catalog.Programs.Select(p => p.Verify.Count == 0 && paths.TryGetValue(p.Id, out var path) ? p with { Verify = [path] } : p).ToList() };
        // If it cannot be saved now, the next device teaches it again.
        try { Store.Save(catalog); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return; }
        Catalog = catalog;
    }

    public void RefreshDisk() => _disk?.Refresh();
    public DiskPlan? PlanDisk() => IsDemo ? DemoPlan.Plan : _disk!.Plan();

    /// <summary>Returns what went wrong, or null.</summary>
    public string? SaveSettings(Settings settings)
    {
        Settings = settings;
        if (SettingsStore.Unreadable) return "settings.json"; // writing now would erase the password in the damaged file
        try { SettingsStore.Save(settings); return null; }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return e.Message; }
    }
}
