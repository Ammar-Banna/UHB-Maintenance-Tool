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
        Store = new(Path.Combine(data, "catalog.json"));
        SettingsStore = new(Path.Combine(data, "settings.json"));
        Settings = SettingsStore.Load();
        _catalog = Store.Load();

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
                ["desktop"] = new DesktopAction(SetupFolder),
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
