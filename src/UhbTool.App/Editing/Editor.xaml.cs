using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Edits the programs and groups. Nothing is changed until it is saved.</summary>
public partial class Editor : Window
{
    /// <summary>Zip is left out: it also needs a destination folder.</summary>
    private static readonly string PickerTypes =
        string.Join(";", CommandBuilder.Supported.Where(t => !CommandBuilder.IsZip(t)).Select(t => "*" + t));

    private readonly AppServices _services;
    private readonly ObservableCollection<ProgramEdit> _programs;
    private readonly ObservableCollection<GroupEdit> _groups;
    private readonly string _before;
    private readonly string? _currentGroup;
    private bool _closeApproved;

    /// <param name="currentGroup">New programs join this group.</param>
    public Editor(AppServices services, string? currentGroup = null)
    {
        _services = services;
        _currentGroup = currentGroup;
        _programs = new(services.Catalog.Programs.Select(p => new ProgramEdit(p)));
        _groups = new(services.Catalog.Groups.Select(g => new GroupEdit(g, _programs)));
        InitializeComponent();
        _before = Snapshot();
        ShowTab();
    }

    private bool OnPrograms => ProgramsTab.IsChecked == true;
    private ProgramEdit? OpenProgram => Form.Content as ProgramEdit;

    private Catalog Build() => new()
    {
        Programs = _programs.Select(p => p.ToProgram()).ToList(),
        Groups = _groups.Select(g => g.ToGroup()).ToList(),
    };

    private string Snapshot() => JsonSerializer.Serialize(Build(), Json.Options);
    private static string NewId() => Guid.NewGuid().ToString("N")[..8];

    // ---- The list ----

    private void Tab_Checked(object sender, RoutedEventArgs e)
    {
        if (IsInitialized) ShowTab();
    }

    private void ShowTab()
    {
        List.ItemsSource = OnPrograms ? _programs : _groups;
        AddButton.Content = Loc.Get(OnPrograms ? "editor.addProgram" : "editor.addGroup");
        List.SelectedIndex = 0;
        ShowNewFiles();
    }

    private void ShowNewFiles()
    {
        var count = OnPrograms ? _services.NewPrograms(Build()).Count : 0;
        AddNewButton.Content = Loc.Get("editor.addNew", count);
        AddNewButton.Visibility = count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private void List_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        Form.Content = List.SelectedItem;
        // Built-in tasks can only leave a group.
        DeleteButton.IsEnabled = List.SelectedItem is GroupEdit or ProgramEdit { IsInstaller: true };
    }

    private void Add_Click(object sender, RoutedEventArgs e) => Select(OnPrograms ? AddProgram() : AddGroup());

    private void Delete_Click(object sender, RoutedEventArgs e)
    {
        var index = List.SelectedIndex;
        if (List.SelectedItem is ProgramEdit program)
        {
            _programs.Remove(program);
            foreach (var member in program.Memberships) member.Group.Members.Remove(member);
        }
        else if (List.SelectedItem is GroupEdit group)
        {
            _groups.Remove(group);
            foreach (var member in group.Members) member.Program.Memberships.Remove(member);
        }
        List.SelectedIndex = Math.Min(index, List.Items.Count - 1);
        ShowNewFiles();
    }

    private ProgramEdit AddProgram(string file = "")
    {
        var program = new ProgramEdit(new() { Id = NewId(), Name = Loc.Get("editor.newProgram"), Steps = [new() { File = file }] });
        _programs.Add(program);
        foreach (var group in _groups) group.Members.Add(new(program, group, group.Id == _currentGroup));
        return program;
    }

    private GroupEdit AddGroup()
    {
        var group = new GroupEdit(new() { Id = NewId(), Name = Loc.Get("editor.newGroup") }, _programs);
        _groups.Add(group);
        return group;
    }

    private void Select(object item)
    {
        List.SelectedItem = item;
        List.ScrollIntoView(item);
    }

    // ---- New files ----

    private async void AddNew_Click(object sender, RoutedEventArgs e) => await AddNewFilesAsync();

    /// <summary>Adds every installer in setupFiles that no program uses yet.</summary>
    public async Task AddNewFilesAsync()
    {
        IsEnabled = false;
        try
        {
            var added = new List<ProgramEdit>();
            foreach (var (file, pattern) in _services.NewPrograms(Build()))
            {
                var program = AddProgram(pattern);
                await DetectAsync(program);
                if (program.Name == Loc.Get("editor.newProgram")) program.Name = SetupFiles.NameFrom(file);
                added.Add(program);
            }
            if (added.Count == 0) return;
            Select(added[0]);
            ShowNote(Loc.Get("editor.added", added.Count));
        }
        finally
        {
            IsEnabled = true;
            ShowNewFiles();
        }
    }

    private async void Browse_Click(object sender, RoutedEventArgs e)
    {
        if (OpenProgram is not { } program) return;
        ShowNote("");
        var folder = _services.SetupFolder;
        Directory.CreateDirectory(folder);
        var picker = new OpenFileDialog { Filter = $"{PickerTypes}|{PickerTypes}", InitialDirectory = folder };
        if (picker.ShowDialog(this) != true) return;

        // A file already inside setupFiles, perhaps in a subfolder, is only referred to.
        var file = Path.GetRelativePath(folder, picker.FileName);
        if (file.StartsWith("..") || Path.IsPathRooted(file))
        {
            file = Path.GetFileName(picker.FileName);
            if (!await CopyInAsync(picker.FileName, file)) return;
        }
        program.File = file.Contains('\\') ? file : SetupFiles.PatternFor(folder, file);
        await DetectAsync(program);
        ShowNewFiles();
    }

    /// <summary>In the background, because installers can be gigabytes. Returns whether the file is there now.</summary>
    private async Task<bool> CopyInAsync(string source, string name)
    {
        if (File.Exists(Path.Combine(_services.SetupFolder, name)))
        {
            ShowProblem(Loc.Get("editor.fileExists", name));
            return false;
        }
        IsEnabled = false;
        try
        {
            await Task.Run(() => SetupFiles.CopyIn(source, _services.SetupFolder));
            return true;
        }
        catch (Exception e) when (AppServices.IsFileError(e))
        {
            ShowProblem(Loc.Get("editor.copyFailed", e.Message));
            return false;
        }
        finally
        {
            IsEnabled = true;
        }
    }

    // ---- Silent options ----

    private async void Detect_Click(object sender, RoutedEventArgs e)
    {
        if (OpenProgram is { } program) await DetectAsync(program);
    }

    private async Task DetectAsync(ProgramEdit program)
    {
        if (FindFile(program) is not { } path) return;
        try { program.Apply(await Task.Run(() => Detect(path))); }
        catch (Exception e) when (AppServices.IsFileError(e) || e is InvalidDataException or System.Xml.XmlException)
        {
            program.Show(Loc.Get("detect.failed", e.Message));
        }
    }

    private static Detection Detect(string path)
    {
        var found = InstallerDetector.Detect(path);
        var isMsi = path.EndsWith(".msi", StringComparison.OrdinalIgnoreCase);
        return isMsi ? found with { ProductName = MsiInfo.ProductName(path) } : found;
    }

    private string? FindFile(ProgramEdit program)
    {
        var path = _services.Inspector.FullPath(program.File.Trim());
        if (File.Exists(path)) return path;
        program.Show(Loc.Get("detect.noFile", program.File));
        return null;
    }

    private void UseSuggestion_Click(object sender, RoutedEventArgs e)
    {
        if (OpenProgram is not { } program) return;
        program.Arguments = program.Suggestion;
        program.Show("");
    }

    private void Common_Click(object sender, RoutedEventArgs e)
    {
        if (OpenProgram is not { } program) return;
        var menu = new ContextMenu
        {
            PlacementTarget = (Button)sender,
            Placement = PlacementMode.Bottom,
            FlowDirection = FlowDirection.LeftToRight,
            MaxHeight = 420,
        };
        foreach (var (type, arguments) in InstallerDetector.CommonOptions)
        {
            // TextBlocks, because a plain header would treat "_" as a shortcut key.
            var item = new MenuItem { Header = new TextBlock { Text = arguments }, InputGestureText = type };
            item.Click += (_, _) => program.Arguments = arguments;
            menu.Items.Add(item);
        }
        menu.IsOpen = true;
    }

    private void Trial_Click(object sender, RoutedEventArgs e)
    {
        if (OpenProgram is not { } program || FindFile(program) is not { } path) return;
        var question = new Question(Loc.Get("trial.title"), Loc.Get("trial.body", program.Label), IsRisky: true);
        if (Dialog.Ask(this, question, Loc.Get("trial.start"), Loc.Get("dialog.cancel")) != 0) return;

        var message = new Question(Loc.Get("trial.running"), program.Label);
        program.Apply(Dialog.While(this, message, Loc.Get("trial.stop"),
            cancel => _services.TryInstallAsync(program.ToProgram(), path, cancel)));
    }

    // ---- Saving and closing ----

    private void Password_Click(object sender, RoutedEventArgs e) => Dialog.SetToolPassword(this, _services);

    private void Save_Click(object sender, RoutedEventArgs e)
    {
        if (Save() is { } problem)
        {
            ShowProblem(problem);
            return;
        }
        _closeApproved = true;
        DialogResult = true;
    }

    /// <summary>Returns what went wrong, or null.</summary>
    private string? Save()
    {
        if (_programs.FirstOrDefault(p => !p.TimeoutIsValid) is { } wrong)
            return Loc.Get("editor.badTimeout", wrong.Label, ProgramDef.MinTimeout, ProgramDef.MaxTimeout);
        var catalog = Build();
        if (catalog.Validate() is { } problem) return Loc.Get(problem);
        return _services.SaveCatalog(catalog) is { } error ? Loc.Get("editor.saveFailed", error) : null;
    }

    /// <summary>For automated runs, where nobody can answer the question about unsaved changes.</summary>
    public void Discard()
    {
        _closeApproved = true;
        Close();
    }

    protected override void OnClosing(CancelEventArgs e)
    {
        var isCopying = !IsEnabled;
        e.Cancel = isCopying || !(_closeApproved || Snapshot() == _before || AskToDiscard());
        base.OnClosing(e);
    }

    private bool AskToDiscard() =>
        Dialog.Ask(this, new(Title, Loc.Get("editor.discard")), Loc.Get("editor.keep"), Loc.Get("editor.discardYes")) == 1;

    // Both use the same place, so showing one clears the other.
    private void ShowProblem(string text) => (Problem.Text, AddedNote.Text) = (text, "");
    private void ShowNote(string text) => (Problem.Text, AddedNote.Text) = ("", text);
}
