using System.Windows;
using System.Windows.Controls;
using UhbTool.Core;

namespace UhbTool.App;

/// <param name="Strong">A line that must not be missed.</param>
/// <param name="IsRisky">Enter then does not press the first button.</param>
public sealed record Question(string Title, string Body, string? Strong = null, bool IsRisky = false);

/// <summary>One dialog for questions and passwords.</summary>
public partial class Dialog : Window
{
    private int _choice = -1;
    private Func<Dialog, string?>? _check;

    /// <param name="buttons">The first one confirms, and the last one of several cancels.</param>
    public Dialog(Question question, params string[] buttons)
    {
        InitializeComponent();
        Title = Heading.Text = question.Title;
        Body.Text = question.Body;
        if (question.Strong is not null)
        {
            Strong.Text = question.Strong;
            Strong.Visibility = Visibility.Visible;
        }
        foreach (var (index, text) in buttons.Index())
        {
            var isFirst = index == 0;
            var button = new Button
            {
                Content = text,
                Margin = new(10, 0, 0, 0),
                IsDefault = isFirst && !question.IsRisky,
                IsCancel = !isFirst && index == buttons.Length - 1,
            };
            if (isFirst) button.Style = (Style)FindResource("Primary");
            button.Click += (_, _) => Press(index);
            Buttons.Children.Insert(0, button);
        }
    }

    // ---- Questions ----

    /// <summary>Returns the number of the button pressed, or -1 when closed.</summary>
    public static int Ask(Window owner, Question question, params string[] buttons)
    {
        var dialog = new Dialog(question, buttons) { Owner = owner };
        dialog.ShowDialog();
        return dialog._choice;
    }

    public static void Tell(Window owner, string message) => Ask(owner, new(Loc.Get("app.title"), message), Loc.Get("dialog.ok"));

    /// <summary>Stays open while the work runs. Its only button cancels the work.</summary>
    public static T While<T>(Window owner, Question message, string stop, Func<CancellationToken, Task<T>> work)
    {
        using var cancel = new CancellationTokenSource();
        var dialog = new Dialog(message) { Owner = owner };
        var button = new Button { Content = stop };
        dialog.Buttons.Children.Add(button);
        var task = work(cancel.Token);

        button.Click += (_, _) => Cancel();
        dialog.Closing += (_, e) =>
        {
            if (task.IsCompleted) return;
            e.Cancel = true;
            Cancel();
        };
        dialog.Loaded += async (_, _) =>
        {
            await Task.WhenAny(task);
            dialog.Close();
        };
        dialog.ShowDialog();
        return task.GetAwaiter().GetResult();

        void Cancel()
        {
            button.IsEnabled = false;
            cancel.Cancel();
        }
    }

    // ---- Passwords ----

    public static bool Login(Window owner, string hash)
    {
        return AskPassword(owner, new(Loc.Get("login.title"), Loc.Get("login.body")), Loc.Get("login.open"), repeat: false, Check) is not null;

        string? Check(string password)
        {
            if (password == "") return Loc.Get("password.empty");
            return PasswordHash.Verify(password, hash) ? null : Loc.Get("login.wrong");
        }
    }

    /// <summary>Returns whether a new password was saved.</summary>
    public static bool SetToolPassword(Window owner, AppServices services)
    {
        var question = new Question(Loc.Get("password.new"), Loc.Get("password.body"));
        if (AskNewPassword(owner, question) is not { } password) return false;
        if (services.SavePassword(password) is not { } problem) return true;
        Tell(owner, Loc.Get("editor.saveFailed", problem));
        return false;
    }

    /// <summary>Asks for the password of the Windows account. Returns null when cancelled.</summary>
    public static string? AskAdminPassword(Window owner) =>
        AskNewPassword(owner, new(Loc.Get("admin.title"), Loc.Get("admin.body")),
            password => PasswordPolicy.Accepts(AdminUserAction.AccountName, password) ? null : Loc.Get("password.policy"));

    private static string? AskNewPassword(Window owner, Question question, Func<string, string?>? alsoCheck = null)
    {
        return AskPassword(owner, question, Loc.Get("dialog.save"), repeat: true, Check);

        string? Check(string password) => password.Length < PasswordHash.MinimumLength
            ? Loc.Get("password.short", PasswordHash.MinimumLength)
            : alsoCheck?.Invoke(password);
    }

    /// <param name="check">Returns what is wrong with the password, or null.</param>
    private static string? AskPassword(Window owner, Question question, string confirm, bool repeat, Func<string, string?> check)
    {
        var dialog = new Dialog(question, confirm, Loc.Get("dialog.cancel")) { Owner = owner, _check = Check };
        dialog.Fields.Visibility = Visibility.Visible;
        if (!repeat) dialog.RepeatFields.Visibility = Visibility.Collapsed;
        dialog.Loaded += (_, _) => dialog.First.Focus();
        return dialog.ShowDialog() == true ? dialog.First.Password : null;

        string? Check(Dialog d)
        {
            var problem = check(d.First.Password);
            return problem is null && repeat && d.First.Password != d.Second.Password ? Loc.Get("password.mismatch") : problem;
        }
    }

    private void Press(int index)
    {
        if (index == 0 && _check?.Invoke(this) is { } problem)
        {
            Problem.Text = problem;
            First.Focus();
            return;
        }
        _choice = index;
        DialogResult = index == 0;
    }
}
