using System.IO;
using System.Windows;
using System.Windows.Automation.Peers;
using System.Windows.Automation.Provider;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;
using Microsoft.Win32;
using UhbTool.App;
using UhbTool.App.Services;
using UhbTool.Core;
using Xunit.Abstractions;

public sealed class AuditProbe(ITestOutputHelper output)
{
    private static T? Find<T>(DependencyObject o, Func<T, bool> match) where T : DependencyObject
    {
        for (var i = 0; i < VisualTreeHelper.GetChildrenCount(o); i++)
        {
            var c = VisualTreeHelper.GetChild(o, i);
            if (c is T t && match(t)) return t;
            if (Find(c, match) is { } f) return f;
        }
        return null;
    }
    private static void Press(Button b) => ((IInvokeProvider)new ButtonAutomationPeer(b)).Invoke();

    [Fact]
    public void Interface()
    {
        var lines = new List<string>();
        var thread = new Thread(() =>
        {
            try
            {
                foreach (var f in typeof(Application).GetFields(System.Reflection.BindingFlags.Static | System.Reflection.BindingFlags.NonPublic).Where(f => f.FieldType == typeof(System.Reflection.Assembly))) f.SetValue(null, typeof(App).Assembly);
                var app = new App { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                app.InitializeComponent();
                var services = new AppServices(demo: true);
                var window = new UhbTool.App.MainWindow(services);
                window.Show();

                var editor = new Editor(services) { Owner = window };
                int asked = 0, ticks = 0;
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
                timer.Tick += (_, _) =>
                {
                    ticks++;
                    if (app.Windows.OfType<Dialog>().FirstOrDefault(d => d.IsVisible) is { } dialog)
                    {
                        asked++;
                        Press(Find<Button>(dialog, b => Equals(b.Content, Loc.Get(asked < 5 ? "editor.keep" : "editor.discardYes")))!);
                        return;
                    }
                    if (ticks == 3) { Find<TextBox>(editor, t => t.Name == "NameEn")!.Text = "changed"; editor.Dispatcher.InvokeAsync(() => Press(Find<Button>(editor, b => b.IsCancel)!)); }
                    if (ticks == 14) { timer.Stop(); editor.Discard(); }
                };
                timer.Start();
                editor.ShowDialog();
                lines.Add($"one press on Cancel, always answering 'keep editing': asked {asked} time(s)");

                var frame = new DispatcherFrame();
                window.Dispatcher.InvokeAsync(async () =>
                {
                    await Task.Delay(3000);
                    try { await window.Model.RunAsync([services.Catalog.Programs[6] with { TimeoutMinutes = -5 }], new()); lines.Add("no error"); }
                    catch (Exception e) { lines.Add($"error during a run: {e.GetType().Name}; phase afterwards = {window.Model.Phase}, menus enabled = {window.Model.Idle}"); }
                    frame.Continue = false;
                });
                Dispatcher.PushFrame(frame);
            }
            catch (Exception e) { lines.Add("PROBE FAILED " + e); }
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        if (!thread.Join(60000)) lines.Add("PROBE TIMED OUT");
        foreach (var l in lines) output.WriteLine("PROBE " + l);
    }

    [Fact]
    public void Learned_paths()
    {
        const string key = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\";
        void With(string id, string name, string? location)
        {
            var found = InstalledApps.Watch("Campus App");
            using (var k = Registry.LocalMachine.CreateSubKey(key + id)) { k.SetValue("DisplayName", name); if (location is not null) k.SetValue("InstallLocation", location); }
            var path = found();
            output.WriteLine($"PROBE '{name}' at '{location}' -> learned {path}; already present on this device: {new WindowsHost().IsPresent(path!)}");
            Registry.LocalMachine.DeleteSubKeyTree(key + id);
        }
        With("probe1", "Microsoft Visual C++ 2015-2022 Redistributable (x64) - 14.40.33810", null);
        With("probe2", "Campus App 3.1", @"C:\Program Files\");
        With("probe3", "Campus App 3.1", @"C:\");
    }

    [Fact]
    public async Task Existing_admin_without_rights()
    {
        WindowsHost.PowerShell("net user Admin 'Pr0be!x9Kq22' /add | Out-Null; net user Admin /active:no | Out-Null");
        var a = new AdminUserAction();
        output.WriteLine($"PROBE a disabled, non-administrator account named Admin: done = {a.IsDone()}");
        WindowsHost.PowerShell("net user Admin /delete | Out-Null");
        try { var r = await a.RunAsync(new() { AdminPassword = "12345678" }, default); output.WriteLine($"PROBE weak password 12345678: ok={r.Ok}"); } catch (Exception e) { output.WriteLine("PROBE weak password: " + e.Message); }
    }

    [Fact]
    public void Split_with_other_free_space()
    {
        var image = Path.Combine(Path.GetTempPath(), "probe.vhdx"); var script = Path.Combine(Path.GetTempPath(), "probe.txt");
        File.WriteAllText(script, $"create vdisk file=\"{image}\" maximum=4000 type=expandable\nattach vdisk\nconvert gpt\ncreate partition primary size=1500\nformat fs=ntfs quick label=Test\nassign letter=T\ncreate partition primary size=300\n");
        WindowsHost.PowerShell($"diskpart /s '{script}' | Out-String");
        try
        {
            var info = WindowsHost.PowerShell("$p = Get-Partition -DriveLetter T; \"$($p.DiskNumber) $($p.Size)\"").Split(' ');
            var letter = ShrinkDiskAction.Split(int.Parse(info[0]), 'T', long.Parse(info[1]), long.Parse(info[1]) - (500L << 20));
            output.WriteLine($"PROBE asked to move 500 MB; BackupDrive is {new DriveInfo(letter).TotalSize >> 20} MB, unused now: {WindowsHost.PowerShell($"(Get-Disk {info[0]}).LargestFreeExtent / 1MB")} MB");
        }
        catch (Exception e) { output.WriteLine("PROBE split: " + e.Message); }
        finally { File.WriteAllText(script, $"select vdisk file=\"{image}\"\ndetach vdisk\n"); WindowsHost.PowerShell($"diskpart /s '{script}' | Out-String"); File.Delete(image); }
    }
}
