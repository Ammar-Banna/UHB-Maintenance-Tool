using System.Windows;

namespace UhbTool.App;

/// <summary>Options: --demo simulates everything; --screenshots FOLDER saves pictures of the demo and exits.</summary>
public partial class App : Application
{
    private Mutex? _onlyCopy;
    private AppServices? _services;

    protected override async void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        var option = Array.IndexOf(e.Args, "--screenshots");
        var pictures = option >= 0 ? e.Args[option + 1] : null;
        var demo = pictures is not null || e.Args.Contains("--demo");
        // Automated runs must fail loudly instead.
        if (pictures is null) DispatcherUnhandledException += (_, error) => error.Handled = Explain(error.Exception);

        _services = new(demo);
        Loc.Instance.Set(_services.Settings.Language);
        _onlyCopy = new(true, "UhbMaintenanceTool", out var isFirst);
        if (!isFirst && !demo)
        {
            MessageBox.Show(Loc.Get("app.alreadyRunning"), Loc.Get("app.title"));
            Shutdown();
            return;
        }

        var window = new MainWindow(_services);
        MainWindow = window;
        window.Show();
        if (pictures is null) return;
        await Screenshots.TakeAsync(window, _services, pictures);
        Shutdown();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        _services?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Returns whether the tool can go on.</summary>
    private bool Explain(Exception error)
    {
        MessageBox.Show(Loc.Get("app.crash", error.Message), Loc.Get("app.title"), MessageBoxButton.OK, MessageBoxImage.Error);
        return MainWindow is { IsLoaded: true };
    }
}
