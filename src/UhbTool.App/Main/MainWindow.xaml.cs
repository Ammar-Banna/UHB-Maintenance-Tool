using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using UhbTool.Core;

namespace UhbTool.App;

public partial class MainWindow : Window
{
    private readonly AppServices _services;

    public MainWindow(AppServices services)
    {
        InitializeComponent();
        _services = services;
        DataContext = Model = new(services);
        Model.Group = Model.Groups.FirstOrDefault();
        Model.Moved += row => Dispatcher.InvokeAsync(() => ScrollTo(row), DispatcherPriority.Loaded);
    }

    public MainViewModel Model { get; }

    // ---- Side panel ----

    private void Language_Click(object sender, RoutedEventArgs e)
    {
        Loc.Instance.Set(Loc.Instance.Language == "ar" ? "en" : "ar");
        SaveSettings(_services.Settings with { Language = Loc.Instance.Language });
        Model.Redraw();
    }

    private void Log_Click(object sender, RoutedEventArgs e)
    {
        try
        {
            if (_services.Log.Read().Count == 0)
            {
                Dialog.Tell(this, Loc.Get("log.empty"));
                return;
            }
            // Made again each time, in the current language.
            _services.SaveWorkbook(Loc.Instance.Language);
        }
        catch (Exception error) when (AppServices.IsFileError(error))
        {
            // Most likely open in Excel already: then show that one.
            if (!File.Exists(_services.Log.WorkbookPath))
            {
                Dialog.Tell(this, Loc.Get("log.failed", error.Message));
                return;
            }
        }
        Open(_services.Log.WorkbookPath);
    }

    private void Manage_Click(object sender, RoutedEventArgs e)
    {
        if (!Unlock()) return;
        var editor = new Editor(_services, Model.Group?.Group.Id) { Owner = this };
        if (editor.ShowDialog() == true) Model.ReloadCatalog();
    }

    private bool Unlock()
    {
        if (_services.SettingsStore.Unreadable)
        {
            Dialog.Tell(this, Loc.Get("login.unreadable"));
            return false;
        }
        return _services.Settings.PasswordHash is { } hash ? Dialog.Login(this, hash) : Dialog.SetToolPassword(this, _services);
    }

    private void SaveSettings(Settings settings)
    {
        if (_services.SaveSettings(settings) is { } problem) Model.Notify(new("editor.saveFailed", problem));
    }

    // ---- Review and run ----

    private void Select_Click(object sender, RoutedEventArgs e) => Model.ToggleAll();
    private async void Back_Click(object sender, RoutedEventArgs e) => await Model.CheckAsync();
    private async void Start_Click(object sender, RoutedEventArgs e) => await StartAsync(Model.Selected);

    private async void Refresh_Click(object sender, RoutedEventArgs e)
    {
        _services.RefreshDisk();
        await Model.CheckAsync();
    }

    private async void Retry_Click(object sender, RoutedEventArgs e)
    {
        // Check again first: a file may have been added since, and disk sizes must be fresh.
        _services.RefreshDisk();
        await Model.CheckAsync(Model.Unfinished.Select(p => p.Id).ToHashSet());
        if (Model.CanStart) await StartAsync(Model.Selected);
    }

    private async Task StartAsync(List<ProgramDef> programs)
    {
        Model.Notify(null);
        Model.SetPreparing(true);
        try
        {
            var technician = Model.Technician.Trim();
            if (technician != _services.Settings.Technician) SaveSettings(_services.Settings with { Technician = technician });

            if (await PrepareAsync(programs) is not var (agreed, inputs))
            {
                Model.SetPreparing(false);
                return;
            }
            await Model.RunAsync(agreed, inputs);
            Scroller.ScrollToTop();
        }
        catch (Exception e)
        {
            await Model.RecoverAsync(e);
        }
    }

    /// <summary>Asks every question before the run, so it can then go on alone. Returns null when it should not start.</summary>
    private async Task<(List<ProgramDef> Programs, RunInputs Inputs)?> PrepareAsync(List<ProgramDef> programs)
    {
        string? password = null;
        if (programs.Any(p => p.Action == "admin-user"))
        {
            password = Dialog.AskAdminPassword(this);
            if (password is null) return null;
        }

        DiskPlan? plan = null;
        if (programs.FirstOrDefault(p => p.Action == "shrink-disk") is { } disk)
        {
            plan = await Task.Run(_services.PlanDisk);
            var answer = plan is null ? DiskAnswer.Skip : AskToSplit(plan);
            if (answer == DiskAnswer.Cancel) return null;
            if (answer == DiskAnswer.Skip) (programs, plan) = (programs.Where(p => p != disk).ToList(), null);
        }
        if (programs.Count == 0) return null;

        if (Model.CloseApps && !_services.IsDemo && await OpenPrograms.CloseAsync() is { Count: > 0 } left)
        {
            Model.Notify(new("run.appsLeft", Loc.List(left)));
            return null;
        }
        return (programs, new() { AdminPassword = password, DiskPlan = plan });
    }

    private enum DiskAnswer { Split, Skip, Cancel }

    private DiskAnswer AskToSplit(DiskPlan plan)
    {
        var sizes = Loc.Get("disk.sizes",
            DiskPlan.Gb(plan.CurrentSystemSize), DiskPlan.Gb(plan.NewSystemSize), DiskPlan.Gb(plan.BackupSize));
        var question = new Question(Loc.Get("disk.title"), Loc.Get("disk.body"), sizes, IsRisky: true);
        return Dialog.Ask(this, question, Loc.Get("disk.confirm"), Loc.Get("disk.skip"), Loc.Get("dialog.cancel")) switch
        {
            0 => DiskAnswer.Split,
            1 => DiskAnswer.Skip,
            _ => DiskAnswer.Cancel,
        };
    }

    private void Stop_Click(object sender, RoutedEventArgs e) => AskToStop();

    private void AskToStop()
    {
        if (Model.Current?.Action == "shrink-disk")
        {
            Dialog.Tell(this, Loc.Get("stop.noForce"));
            return;
        }
        var question = new Question(Loc.Get("stop.title"), Loc.Get("stop.body"));
        var choice = Dialog.Ask(this, question, Loc.Get("stop.after"), Loc.Get("stop.now"), Loc.Get("dialog.cancel"));
        if (choice is 0 or 1) Model.Stop(now: choice == 1);
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        if (Model.InRun)
        {
            e.Cancel = true;
            AskToStop();
        }
        base.OnClosing(e);
    }

    private void ScrollTo(TaskRow row)
    {
        var index = Model.Sections.FindIndex(s => s.Rows.Contains(row));
        if (Sections.ItemContainerGenerator.ContainerFromIndex(index) is not { } section) return;
        // With a little of the rows around it.
        if (FindRow(section) is { } element) element.BringIntoView(new(0, -60, 1, element.ActualHeight + 120));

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

    // ---- Results ----

    private void Report_Click(object sender, RoutedEventArgs e) => Open(Model.ReportPath!);

    private void Restart_Click(object sender, RoutedEventArgs e)
    {
        var question = new Question(Loc.Get("restart.title"), Loc.Get("restart.body"), IsRisky: true);
        if (Dialog.Ask(this, question, Loc.Get("restart.confirm"), Loc.Get("dialog.cancel")) != 0) return;
        if (_services.IsDemo)
        {
            Dialog.Tell(this, Loc.Get("restart.demo"));
            return;
        }
        try { Power.Restart(); }
        catch (Win32Exception error) { Dialog.Tell(this, Loc.Get("restart.failed", error.Message)); }
    }

    /// <summary>Through Explorer, so the other program does not inherit administrator rights.</summary>
    private void Open(string path)
    {
        try { Process.Start("explorer.exe", $"\"{path}\""); }
        catch (Win32Exception error) { Dialog.Tell(this, Loc.Get("done.openFailed", error.Message)); }
    }
}
