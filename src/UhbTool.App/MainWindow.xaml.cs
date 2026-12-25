using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using UhbTool.App.Services;
using UhbTool.Core;

namespace UhbTool.App;

public partial class MainWindow : Window
{
    private readonly AppServices _services;
    public MainViewModel Model { get; }

    public MainWindow(AppServices services)
    {
        InitializeComponent();
        _services = services;
        DataContext = Model = new(services);
        Model.Group = Model.Groups.FirstOrDefault();
        Model.Moved += row => Dispatcher.InvokeAsync(() => ScrollTo(row), DispatcherPriority.Loaded);
    }

    private void ScrollTo(TaskRow row)
    {
        for (var i = 0; i < Model.Sections.Count; i++)
        {
            if (!Model.Sections[i].Rows.Contains(row) || Sections.ItemContainerGenerator.ContainerFromIndex(i) is not DependencyObject section) continue;
            if (FindRow(section) is { } element) element.BringIntoView(new(0, -60, 1, element.ActualHeight + 120));
        }

        FrameworkElement? FindRow(DependencyObject parent)
        {
            for (var i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                if (child is ContentPresenter presenter && presenter.Content == row) return presenter;
                if (FindRow(child) is { } found) return found;
            }
            return null;
        }
    }

    private void Language_Click(object sender, RoutedEventArgs e)
    {
        Loc.Instance.Set(Loc.Instance.Language == "ar" ? "en" : "ar");
        _services.SaveSettings(_services.Settings with { Language = Loc.Instance.Language });
        Model.Redraw();
    }

    private void Select_Click(object sender, RoutedEventArgs e) => Model.ToggleAll();
    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        _services.RefreshDisk();
        await Model.CheckAsync();
    }

    private async void Back_Click(object sender, RoutedEventArgs e) => await Model.CheckAsync();
    private async void Start_Click(object sender, RoutedEventArgs e) => await StartAsync(Model.Selected);

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        // Check again first: a file may have been added since, and disk sizes must be fresh.
        _services.RefreshDisk();
        await Model.CheckAsync(Model.Failed.Select(p => p.Id).ToHashSet());
        if (Model.CanStart) await StartAsync(Model.Selected);
    }

    private async Task StartAsync(List<ProgramDef> programs)
    {
        Model.Notify(null);
        Model.SetPreparing(true);

        var technician = Model.Technician.Trim();
        if (technician != _services.Settings.Technician) _services.SaveSettings(_services.Settings with { Technician = technician });

        // Every question comes before the run, so it can then go on alone.
        string? password = null;
        if (programs.Any(p => p.Action == "admin-user"))
        {
            password = Dialog.NewPassword(this, Loc.Get("admin.title"), Loc.Get("admin.body"));
            if (password is null) { Model.SetPreparing(false); return; }
        }

        DiskPlan? plan = null;
        if (programs.FirstOrDefault(p => p.Action == "shrink-disk") is { } disk)
        {
            plan = await Task.Run(_services.PlanDisk);
            var choice = plan is null ? 1 : Dialog.Ask(this, Loc.Get("disk.title"), Loc.Get("disk.body"),
                Loc.Get("disk.sizes", DiskPlan.Gb(plan.CurrentSystemSize), DiskPlan.Gb(plan.NewSystemSize), DiskPlan.Gb(plan.BackupSize)),
                Loc.Get("disk.confirm"), Loc.Get("disk.skip"), Loc.Get("dialog.cancel"));
            if (choice == 1) { programs = programs.Where(p => p != disk).ToList(); plan = null; }
            else if (choice != 0) { Model.SetPreparing(false); return; }
        }
        if (programs.Count == 0) { Model.SetPreparing(false); return; }

        if (Model.CloseApps && !_services.IsDemo)
        {
            var left = await Desktop.ClosePrograms();
            if (left.Count > 0)
            {
                Model.SetPreparing(false);
                Model.Notify(new("run.appsLeft", string.Join(", ", left)));
                return;
            }
        }

        await Model.RunAsync(programs, new() { AdminPassword = password, DiskPlan = plan });
        Scroller.ScrollToTop();
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => AskToStop();

    private void AskToStop()
    {
        if (Model.Current?.Action == "shrink-disk") { Dialog.Tell(this, Loc.Get("stop.noForce")); return; }
        var choice = Dialog.Ask(this, Loc.Get("stop.title"), Loc.Get("stop.body"), null, Loc.Get("stop.after"), Loc.Get("stop.now"), Loc.Get("dialog.cancel"));
        if (choice is 0 or 1) Model.Stop(now: choice == 1);
    }

    private void Report_Click(object sender, RoutedEventArgs e)
    {
        Open(Model.ReportPath!);
    }

    private void Log_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_services.Log.Read().Count == 0) { Dialog.Tell(this, Loc.Get("log.empty")); return; }
            // Made again each time, in the current language.
            _services.Log.SaveWorkbook(Loc.Instance.Language);
        }
        // Most likely open in Excel already: show that one.
        catch (Exception error) when (error is IOException or UnauthorizedAccessException)
        {
            if (!File.Exists(_services.Log.WorkbookPath)) { Dialog.Tell(this, Loc.Get("log.failed", error.Message)); return; }
        }
        Open(_services.Log.WorkbookPath);
    }

    private void Open(string path)
    {
        // Through Explorer, so the other program does not inherit administrator rights.
        try { Process.Start("explorer.exe", $"\"{path}\""); }
        catch (Win32Exception error) { Dialog.Tell(this, Loc.Get("done.openFailed", error.Message)); }
    }

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        if (Dialog.Ask(this, Loc.Get("restart.title"), Loc.Get("restart.body"), null, Loc.Get("restart.confirm"), Loc.Get("dialog.cancel")) != 0) return;
        if (_services.IsDemo) { Dialog.Tell(this, Loc.Get("restart.demo")); return; }
        try { Desktop.Restart(); }
        catch (Win32Exception error) { Dialog.Tell(this, Loc.Get("restart.failed", error.Message)); }
    }

    private void Manage_Click(object sender, RoutedEventArgs e)
    {
        if (!Unlock()) return;
        if (new Editor(_services, Model.Group?.Group.Id) { Owner = this }.ShowDialog() == true) Model.ReloadCatalog();
    }

    private bool Unlock()
    {
        if (_services.SettingsStore.Unreadable) { Dialog.Tell(this, Loc.Get("login.unreadable")); return false; }
        if (_services.Settings.PasswordHash is { } hash) return Dialog.Login(this, hash);
        return SetPassword(this, _services);
    }

    public static bool SetPassword(Window owner, AppServices services)
    {
        if (Dialog.NewPassword(owner, Loc.Get("password.new"), Loc.Get("password.body")) is not { } password) return false;
        var before = services.Settings;
        if (services.SaveSettings(before with { PasswordHash = PasswordHash.Create(password) }) is not { } problem) return true;
        services.Settings = before;
        Dialog.Tell(owner, Loc.Get("editor.saveFailed", problem));
        return false;
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (Model.InRun) { e.Cancel = true; AskToStop(); }
        base.OnClosing(e);
    }
}
