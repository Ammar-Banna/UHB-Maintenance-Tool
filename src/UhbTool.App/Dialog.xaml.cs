using System.Windows;
using System.Windows.Controls;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>One dialog for questions and passwords. <see cref="Choice"/> is the button pressed, or -1 when closed.</summary>
public partial class Dialog : Window
{
    private Func<Dialog, string?>? _check;
    public int Choice { get; private set; } = -1;

    public Dialog(string title, string body, string? strong, params string[] buttons)
    {
        InitializeComponent();
        Title = Heading.Text = title;
        Body.Text = body;
        if (strong is not null) { Strong.Text = strong; Strong.Visibility = Visibility.Visible; }
        for (var i = 0; i < buttons.Length; i++)
        {
            var index = i;
            var button = new Button { Content = buttons[i], Margin = new(10, 0, 0, 0), IsDefault = i == 0 && strong is null, // Enter must not split a disk
                IsCancel = i > 0 && i == buttons.Length - 1 };
            if (i == 0) button.Style = (Style)FindResource("Primary");
            button.Click += (_, _) => Press(index);
            Buttons.Children.Insert(0, button);
        }
    }

    private void Press(int index)
    {
        if (index == 0 && _check?.Invoke(this) is { } problem) { Problem.Text = problem; First.Focus(); return; }
        Choice = index;
        DialogResult = index == 0;
    }

    public static int Ask(Window owner, string title, string body, string? strong, params string[] buttons)
    {
        var dialog = new Dialog(title, body, strong, buttons) { Owner = owner };
        dialog.ShowDialog();
        return dialog.Choice;
    }

    public static void Tell(Window owner, string message) => Ask(owner, Loc.Get("app.title"), message, null, Loc.Get("dialog.ok"));

    /// <summary>Asks for a new password twice. Returns null when cancelled.</summary>
    public static string? NewPassword(Window owner, string title, string body) =>
        ForPassword(owner, title, body, Loc.Get("dialog.save"), repeat: true, d =>
            d.First.Password.Length < PasswordHash.MinimumLength ? Loc.Get("password.short", PasswordHash.MinimumLength)
            : d.First.Password != d.Second.Password ? Loc.Get("password.mismatch") : null);

    /// <summary>Stays open while the work runs. Its only button cancels the work.</summary>
    public static T While<T>(Window owner, string title, string body, string stop, Func<CancellationToken, Task<T>> work)
    {
        using var cancel = new CancellationTokenSource();
        var dialog = new Dialog(title, body, null) { Owner = owner };
        var button = new Button { Content = stop };
        button.Click += (_, _) => { button.IsEnabled = false; cancel.Cancel(); };
        dialog.Buttons.Children.Add(button);
        var task = work(cancel.Token);
        dialog.Closing += (_, e) => { if (!task.IsCompleted) { e.Cancel = true; button.IsEnabled = false; cancel.Cancel(); } };
        dialog.Loaded += async (_, _) => { await Task.WhenAny(task); dialog.Close(); };
        dialog.ShowDialog();
        return task.GetAwaiter().GetResult();
    }

    public static bool Login(Window owner, string hash) =>
        ForPassword(owner, Loc.Get("login.title"), Loc.Get("login.body"), Loc.Get("login.open"), repeat: false, d =>
            d.First.Password == "" ? Loc.Get("password.empty") : PasswordHash.Verify(d.First.Password, hash) ? null : Loc.Get("login.wrong")) is not null;

    private static string? ForPassword(Window owner, string title, string body, string ok, bool repeat, Func<Dialog, string?> check)
    {
        var dialog = new Dialog(title, body, null, ok, Loc.Get("dialog.cancel")) { Owner = owner, _check = check };
        dialog.Fields.Visibility = Visibility.Visible;
        if (!repeat) dialog.RepeatFields.Visibility = Visibility.Collapsed;
        dialog.Loaded += (_, _) => dialog.First.Focus();
        return dialog.ShowDialog() == true ? dialog.First.Password : null;
    }
}
