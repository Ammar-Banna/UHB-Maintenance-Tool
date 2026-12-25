using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using UhbTool.App.Services;
using UhbTool.Core;
using Xunit.Abstractions;

/// <summary>Tests that change the device. They run only on a throwaway machine that sets UHB_DEVICE_TESTS=1.</summary>
public sealed class DeviceFactAttribute : FactAttribute
{
    public DeviceFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("UHB_DEVICE_TESTS") != "1") Skip = "Changes the device; set UHB_DEVICE_TESTS=1 on a disposable machine.";
    }
}

public sealed class WindowsTests(ITestOutputHelper output) : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("uhb أداة ").FullName;
    private readonly WindowsHost _host = new();
    public void Dispose() => Directory.Delete(_dir, true);

    [Fact]
    public async Task Runs_a_script_from_an_arabic_path_and_reports_its_exit_code()
    {
        var script = Path.Combine(_dir, "تثبيت برنامج.ps1");
        File.WriteAllText(script, "param($a) exit $a");
        Assert.Equal(7, await _host.RunAsync(CommandBuilder.Build(new() { Arguments = "7" }, script), default));
    }

    [Fact]
    public async Task Stopping_ends_the_process_quickly()
    {
        using var cancel = new CancellationTokenSource(1500);
        var clock = Stopwatch.StartNew();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => _host.RunAsync(new("ping.exe", "-n 60 127.0.0.1"), cancel.Token));
        Assert.True(clock.Elapsed < TimeSpan.FromSeconds(20));
    }

    [Fact]
    public async Task Extracts_zip_and_leaves_no_staging_folder()
    {
        var zip = Path.Combine(_dir, "a.zip");
        using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
        using (var writer = new StreamWriter(archive.CreateEntry("eclipse/eclipse.exe").Open())) writer.Write("x");
        var target = Path.Combine(_dir, "out");
        await _host.ExtractZipAsync(zip, target, default);
        Assert.True(_host.IsPresent(Path.Combine(target, "eclipse", "eclipse.exe")));
        Assert.Single(Directory.GetFileSystemEntries(target));
    }

    [Fact]
    public void Checks_paths_and_store_apps()
    {
        Assert.True(_host.IsPresent(@"%SystemRoot%\System32"));
        Assert.False(_host.IsPresent("appx:NoSuchApp12345"));
        Assert.True(_host.IsPresent(@"%SystemRoot%\Sys*32\cmd.exe"));
    }

    [Fact]
    public void The_same_account_is_not_reported_as_another_user() => Assert.Null(Desktop.OtherSignedInUser());

    [Fact]
    public void Reads_the_device_for_the_log()
    {
        var device = DeviceReader.Read();
        output.WriteLine($"DEVICE {device}");
        Assert.Equal(Environment.MachineName, device.Name);
        Assert.NotEqual("", device.Model);
    }

    [Fact]
    public void PowerShell_errors_carry_their_message()
    {
        Assert.Equal("مرحبا", WindowsHost.PowerShell("'مرحبا'"));
        Assert.Contains("boom", Assert.Throws<InvalidOperationException>(() => WindowsHost.PowerShell("throw 'boom'")).Message);
    }

    [DeviceFact]
    public async Task Splits_the_real_disk_or_explains_why_not()
    {
        var action = new ShrinkDiskAction();
        var blocker = action.Blocker();
        output.WriteLine("Blocker: " + blocker?.In("en"));
        Assert.False(blocker?.Key == "disk.unreadable", blocker?.In("en"));
        Assert.Equal("disk.notConfirmed", (await action.RunAsync(new(), default)).Detail.Key);
        if (action.Plan() is not { } plan) return;

        Assert.Equal("disk.changed", (await action.RunAsync(new() { DiskPlan = plan with { BackupSize = 1 } }, default)).Detail.Key);
        var result = await action.RunAsync(new() { DiskPlan = plan }, default);
        output.WriteLine($"{plan}: {result.Detail.In("en")}");
        Assert.True(result.Ok, result.Detail.In("en"));
        Assert.True(action.IsDone());
    }

    [DeviceFact]
    public void Splits_a_virtual_disk_and_keeps_its_files()
    {
        // diskpart scripts are not Unicode, so stay out of the Arabic test folder.
        var image = Path.Combine(Path.GetTempPath(), "uhb-test.vhdx");
        var script = Path.Combine(Path.GetTempPath(), "uhb-diskpart.txt");
        File.WriteAllText(script, $"create vdisk file=\"{image}\" maximum=3000 type=expandable\nattach vdisk\nconvert gpt\ncreate partition primary\nformat fs=ntfs quick label=Test\nassign letter=T\n");
        output.WriteLine(WindowsHost.PowerShell($"diskpart /s '{script}' | Out-String"));
        try
        {
            File.WriteAllText(@"T:\important.txt", "ملف مهم");
            var info = WindowsHost.PowerShell("$p = Get-Partition -DriveLetter T; \"$($p.DiskNumber) $($p.Size)\"").Split(' ');
            var (disk, size) = (int.Parse(info[0]), long.Parse(info[1]));

            var letter = ShrinkDiskAction.Split(disk, 'T', size, size - (1L << 30));

            Assert.Equal("BackupDrive", new DriveInfo(letter).VolumeLabel);
            Assert.InRange(new DriveInfo(letter).TotalSize, 900L << 20, 1100L << 20);
            Assert.Equal("ملف مهم", File.ReadAllText(@"T:\important.txt"));
        }
        finally
        {
            File.WriteAllText(script, $"select vdisk file=\"{image}\"\ndetach vdisk\n");
            WindowsHost.PowerShell($"diskpart /s '{script}' | Out-String");
            File.Delete(script);
            File.Delete(image);
        }
    }

    [DeviceFact]
    public async Task Creates_the_admin_account_once()
    {
        var action = new AdminUserAction();
        Assert.False(action.IsDone());
        var result = await action.RunAsync(new() { AdminPassword = "T3st!" + Guid.NewGuid().ToString("N")[..16] }, default);
        Assert.True(result.Ok, result.Detail.In("en"));
        Assert.True(action.IsDone());
        Assert.Equal("True", WindowsHost.PowerShell("[bool](Get-LocalGroupMember -SID S-1-5-32-544 | Where-Object Name -like '*\\Admin')"));
    }

    [DeviceFact]
    public async Task Applies_system_settings()
    {
        var action = new SystemSettingsAction(_host);
        var result = await action.RunAsync(new(), default);
        Assert.True(result.Ok, result.Detail.In("en"));
        Assert.True(action.IsDone());
    }

    [DeviceFact]
    public async Task Tidies_the_desktop()
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        File.WriteAllText(Path.Combine(desktop, "Google Docs.lnk"), "x");
        Assert.True((await new DesktopAction().RunAsync(new(), default)).Ok);
        Assert.False(File.Exists(Path.Combine(desktop, "Google Docs.lnk")));
    }
}
