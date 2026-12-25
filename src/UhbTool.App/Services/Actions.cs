using System.DirectoryServices.AccountManagement;
using System.IO;
using System.Runtime.InteropServices;
using System.Security.Principal;
using System.Text.Json;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App.Services;

/// <summary>Adds the local administrator account "Admin".</summary>
public sealed class AdminUserAction : IBuiltInAction
{
    private const string Name = "Admin";
    // Well-known SIDs, because group names are translated on Arabic Windows.
    private static readonly string[] Groups =
    [
        "S-1-5-32-544", // Administrators
        "S-1-5-32-545", // Users
        "S-1-5-32-555", // Remote Desktop Users
        "S-1-5-32-580", // Remote Management Users
    ];

    public bool IsDone()
    {
        using var machine = new PrincipalContext(ContextType.Machine);
        using var user = UserPrincipal.FindByIdentity(machine, IdentityType.SamAccountName, Name);
        return user is not null;
    }

    public Msg? Blocker() => null;

    public Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel) => Task.Run(() =>
    {
        if (string.IsNullOrEmpty(inputs.AdminPassword)) return new ActionResult(false, new("admin.noPassword"));
        using var machine = new PrincipalContext(ContextType.Machine);
        using var user = new UserPrincipal(machine, Name, inputs.AdminPassword, enabled: true)
        {
            DisplayName = Name, Description = "Local User", PasswordNeverExpires = true, UserCannotChangePassword = true,
        };
        user.Save();
        try
        {
            foreach (var sid in Groups)
            {
                using var group = GroupPrincipal.FindByIdentity(machine, IdentityType.Sid, new SecurityIdentifier(sid).Value);
                if (group is null || group.Members.Contains(user)) continue;
                group.Members.Add(user);
                group.Save();
            }
        }
        catch
        {
            user.Delete(); // half an administrator account would look finished next time
            throw;
        }
        return new ActionResult(true, new("admin.done"));
    }, cancel);
}

public sealed class SystemSettingsAction(IHost host) : IBuiltInAction
{
    private const string Root = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\";
    private static readonly (string Key, string Name, int Value)[] Values =
    [
        (Root + @"Explorer\Advanced", "TaskbarAl", 0),                 // taskbar aligned to the edge
        (Root + "Search", "SearchboxTaskbarMode", 1),                  // search as an icon
        (Root + "BackgroundAccessApplications", "GlobalUserDisabled", 1),
        (Root + "BackgroundAccessApplications", "UserDisabled", 1),
        (Icons, "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0),          // This PC
        (Icons, "{208D2C60-3AEA-1069-A2D7-08002B30309D}", 0),          // Network
        (Icons, "{59031a47-3f72-44a7-89c5-5595fe6b30ee}", 0),          // User's files
        (Icons, "{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", 0),          // Control Panel
    ];
    private const string Icons = Root + @"Explorer\HideDesktopIcons\NewStartPanel";

    public bool IsDone() => Values.All(v => Registry.GetValue(v.Key, v.Name, null) is int current && current == v.Value);
    public Msg? Blocker() => null;

    public async Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel)
    {
        // Power first: IsDone only looks at the registry, so a failure here must leave the task open.
        foreach (var option in new[] { "monitor-timeout-ac", "standby-timeout-ac" })
        {
            var code = await host.RunAsync(new("powercfg.exe", $"/change {option} 0"), cancel);
            if (code != 0) return new(false, new("result.exitCode", code));
        }
        foreach (var (key, name, value) in Values) Registry.SetValue(key, name, value, RegistryValueKind.DWord);
        return new(true, new("settings.done"));
    }
}

/// <summary>Swaps the three Google Docs shortcuts for one Drive shortcut and leaves the Apex One installer on the desktop.</summary>
public sealed class DesktopAction(string setupFolder) : IBuiltInAction
{
    public bool IsDone() => false;
    public Msg? Blocker() => null;

    public Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel) => Task.Run(() =>
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        foreach (var name in new[] { "Google Docs", "Google Sheets", "Google Slides" }) File.Delete(Path.Combine(desktop, name + ".lnk"));

        CopyIfPresent(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), "Google Drive.lnk"));
        CopyIfPresent(Path.Combine(setupFolder, "apexoneagent.msi"));
        return new ActionResult(true, new("desktop.done"));

        void CopyIfPresent(string source)
        {
            if (File.Exists(source)) File.Copy(source, Path.Combine(desktop, Path.GetFileName(source)), overwrite: true);
        }
    }, cancel);
}

/// <summary>Shrinks C and creates the BackupDrive partition.</summary>
public sealed class ShrinkDiskAction : IBuiltInAction
{
    private sealed record Raw(int Number, long DiskSize, long SystemSize, long Minimum, bool Mbr, int Partitions, bool Backup);

    private Raw? _raw;
    private string? _error;
    private readonly Lock _reading = new();

    /// <summary>Forgets the sizes read earlier; reading them is slow, so they are kept between checks.</summary>
    public void Refresh() => (_raw, _error) = (null, null);

    private Raw? Read()
    {
        lock (_reading) return ReadOnce();
    }

    private Raw? ReadOnce()
    {
        if (_raw is not null || _error is not null) return _raw;
        try
        {
            var json = WindowsHost.PowerShell("""
                $c = Get-Partition -DriveLetter C
                $d = Get-Disk -Number $c.DiskNumber
                $all = @(Get-Partition -DiskNumber $d.Number)
                @{
                  number = [int]$d.Number; diskSize = [long]$d.Size; systemSize = [long]$c.Size
                  minimum = [long](Get-PartitionSupportedSize -DriveLetter C).SizeMin
                  mbr = ($d.PartitionStyle -eq 'MBR'); partitions = $all.Count
                  backup = @($all | Get-Volume -ErrorAction SilentlyContinue | Where-Object FileSystemLabel -eq 'BackupDrive').Count -gt 0
                } | ConvertTo-Json -Compress
                """);
            _raw = JsonSerializer.Deserialize<Raw>(json, Json.Options);
        }
        catch (Exception e) when (e is InvalidOperationException or JsonException or System.ComponentModel.Win32Exception)
        {
            _error = e.Message;
        }
        return _raw;
    }

    private (DiskPlan? Plan, Msg? Problem) MakePlan() => Read() is { } r
        ? DiskPlan.Create(new(r.DiskSize, r.SystemSize, r.Minimum, r.Mbr, r.Partitions, r.Backup))
        : (null, new("disk.unreadable", _error ?? ""));

    public bool IsDone() => Read()?.Backup ?? false;
    public Msg? Blocker() => MakePlan().Problem;
    public DiskPlan? Plan() => MakePlan().Plan;

    // Deliberately ignores cancellation: stopping half way through could damage the disk.
    public Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel) => Task.Run(() =>
    {
        if (inputs.DiskPlan is not { } agreed) return new ActionResult(false, new("disk.notConfirmed"));
        Refresh();
        var (plan, problem) = MakePlan();
        if (problem is not null) return new ActionResult(false, problem);
        if (plan != agreed) return new ActionResult(false, new("disk.changed"));
        try
        {
            var letter = Split(_raw!.Number, 'C', plan.CurrentSystemSize, plan.NewSystemSize);
            return new ActionResult(true, new("disk.done", letter, DiskPlan.Gb(plan.BackupSize)));
        }
        catch (InvalidOperationException e)
        {
            return new ActionResult(false, new("disk.failed", e.Message));
        }
        finally
        {
            Refresh();
        }
    }, CancellationToken.None);

    /// <summary>Shrinks a partition and formats the freed space. On failure the original size is restored.</summary>
    public static string Split(int disk, char letter, long currentSize, long newSize) => WindowsHost.PowerShell($$"""
        Resize-Partition -DriveLetter {{letter}} -Size {{newSize}}
        $new = $null
        try {
          $new = New-Partition -DiskNumber {{disk}} -UseMaximumSize
          $new | Format-Volume -FileSystem NTFS -NewFileSystemLabel 'BackupDrive' -Confirm:$false | Out-Null
          $new | Add-PartitionAccessPath -AssignDriveLetter
          (Get-Partition -DiskNumber {{disk}} -PartitionNumber $new.PartitionNumber).DriveLetter
        } catch {
          $reason = $_
          if ($new) { $new | Remove-Partition -Confirm:$false }
          Resize-Partition -DriveLetter {{letter}} -Size {{currentSize}}
          throw $reason
        }
        """);
}

/// <summary>Prepares the university logo at this screen's size and opens the HackBGRT setup.</summary>
public sealed partial class BootLogoAction(IHost host, string folder) : IBuiltInAction
{
    private string Setup => Path.Combine(folder, "setup.exe");

    public bool IsDone() => false;

    public Msg? Blocker()
    {
        if (!File.Exists(Setup)) return new("bootlogo.missing");
        if (!GetFirmwareType(out var type) || type != 2) return new("bootlogo.notUefi");
        return Registry.GetValue(@"HKEY_LOCAL_MACHINE\SYSTEM\CurrentControlSet\Control\SecureBoot\State", "UEFISecureBootEnabled", 0) is 1
            ? new("bootlogo.secureBoot") : null;
    }

    public async Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel)
    {
        Application.Current.Dispatcher.Invoke(() => WriteSplash(Path.Combine(folder, "splash.bmp"), GetSystemMetrics(0), GetSystemMetrics(1)));
        var code = await host.RunAsync(new(Setup, "", folder), cancel);
        return code == 0 ? new(true, new("bootlogo.done")) : new(false, new("result.exitCode", code));
    }

    private static void WriteSplash(string path, int width, int height)
    {
        var logo = new BitmapImage(new Uri("pack://application:,,,/Assets/splash.png"));
        var scale = Math.Min((double)width / logo.PixelWidth, (double)height / logo.PixelHeight);
        var (w, h) = (logo.PixelWidth * scale, logo.PixelHeight * scale);
        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(Brushes.Black, null, new Rect(0, 0, width, height));
            draw.DrawImage(logo, new Rect((width - w) / 2, (height - h) / 2, w, h));
        }
        var bitmap = new RenderTargetBitmap(width, height, 96, 96, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        var encoder = new BmpBitmapEncoder { Frames = { BitmapFrame.Create(new FormatConvertedBitmap(bitmap, PixelFormats.Bgr24, null, 0)) } };
        using var file = File.Create(path);
        encoder.Save(file);
    }

    [LibraryImport("kernel32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFirmwareType(out int type);

    [LibraryImport("user32.dll")]
    private static partial int GetSystemMetrics(int index);
}
