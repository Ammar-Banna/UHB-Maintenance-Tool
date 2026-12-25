using System.Windows;
using UhbTool.App.Services;

namespace UhbTool.App;

/// <summary>Options: --demo simulates everything; --screenshots FOLDER saves pictures of the demo and exits.</summary>
public partial class App : Application
{
    private Mutex? _single;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var shots = Array.IndexOf(e.Args, "--screenshots");
        var demo = shots >= 0 || e.Args.Contains("--demo");
        DispatcherUnhandledException += (_, error) =>
        {
            if (shots >= 0) return; // let automated runs fail loudly
            MessageBox.Show(Loc.Get("app.crash", error.Exception.Message), Loc.Get("app.title"), MessageBoxButton.OK, MessageBoxImage.Error);
            error.Handled = MainWindow is { IsLoaded: true };
        };

        var services = new AppServices(demo);
        Loc.Instance.Set(services.Settings.Language);
        _single = new Mutex(true, "UhbMaintenanceTool", out var first);
        if (!first && !demo)
        {
            MessageBox.Show(Loc.Get("app.alreadyRunning"), Loc.Get("app.title"));
            Shutdown();
            return;
        }

        var window = new MainWindow(services);
        MainWindow = window;
        window.Show();
        if (shots < 0) return;
        await Screenshots.TakeAsync(window, services, e.Args[shots + 1]);
        Shutdown();
    }
}
