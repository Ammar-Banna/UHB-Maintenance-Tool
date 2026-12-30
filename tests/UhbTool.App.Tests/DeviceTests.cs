using System.IO;
using UhbTool.App;
using Xunit.Abstractions;

/// <summary>The built-in tasks, carried out for real.</summary>
public sealed class DeviceTests(ITestOutputHelper output)
{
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
    public void Uses_only_the_space_it_was_given() => WithVirtualDisk("size=1500", (disk, size) =>
    {
        var letter = ShrinkDiskAction.Split(disk, 'T', size - (500L << 20));
        Assert.InRange(new DriveInfo(letter).TotalSize, 480L << 20, 501L << 20); // more than 1 GB of the disk was free already
    });

    [DeviceFact]
    public void Splits_a_virtual_disk_and_keeps_its_files() => WithVirtualDisk("", (disk, size) =>
    {
        File.WriteAllText(@"T:\important.txt", "ملف مهم");
        var letter = ShrinkDiskAction.Split(disk, 'T', size - (1L << 30));

        Assert.Equal("BackupDrive", new DriveInfo(letter).VolumeLabel);
        Assert.InRange(new DriveInfo(letter).TotalSize, 900L << 20, 1100L << 20);
        Assert.Equal("ملف مهم", File.ReadAllText(@"T:\important.txt"));
    });

    /// <summary>Makes a 3 GB disk with one partition, T, and removes it afterwards.</summary>
    private void WithVirtualDisk(string partition, Action<int, long> test)
    {
        // diskpart scripts are not Unicode, so stay out of the Arabic test folder.
        var image = Path.Combine(Path.GetTempPath(), "uhb-test.vhdx");
        void DiskPart(params string[] lines)
        {
            var script = Path.Combine(Path.GetTempPath(), "uhb-diskpart.txt");
            File.WriteAllLines(script, lines);
            output.WriteLine(PowerShell.Run($"diskpart /s '{script}' | Out-String"));
            File.Delete(script);
        }

        DiskPart(
            $"create vdisk file=\"{image}\" maximum=3000 type=expandable", "attach vdisk", "convert gpt",
            "create partition primary " + partition, "format fs=ntfs quick label=Test", "assign letter=T");
        try
        {
            var info = PowerShell.Run("$p = Get-Partition -DriveLetter T; \"$($p.DiskNumber) $($p.Size)\"").Split(' ');
            test(int.Parse(info[0]), long.Parse(info[1]));
        }
        finally
        {
            DiskPart($"select vdisk file=\"{image}\"", "detach vdisk");
            File.Delete(image);
        }
    }

    [DeviceFact]
    public async Task Creates_the_admin_account_once()
    {
        var action = new AdminUserAction();
        PowerShell.Run("if (Get-LocalUser Admin -ErrorAction SilentlyContinue) { Remove-LocalUser Admin }");
        Assert.False(action.IsDone());
        var result = await action.RunAsync(new() { AdminPassword = "T3st!" + Guid.NewGuid().ToString("N")[..16] }, default);
        Assert.True(result.Ok, result.Detail.In("en"));
        Assert.True(action.IsDone());
        Assert.Equal("True", PowerShell.Run("[bool](Get-LocalGroupMember -SID S-1-5-32-544 | Where-Object Name -like '*\\Admin')"));
    }

    [DeviceFact]
    public async Task Repairs_an_admin_account_that_cannot_be_used()
    {
        var password = "T3st!" + Guid.NewGuid().ToString("N")[..8];
        PowerShell.Run("if (Get-LocalUser Admin -ErrorAction SilentlyContinue) { Remove-LocalUser Admin }");
        PowerShell.Run($"net user Admin '{password}' /add | Out-Null; net user Admin /active:no | Out-Null");
        Assert.Equal("False", PowerShell.Run("(Get-LocalUser Admin).Enabled"));
        var action = new AdminUserAction();
        Assert.False(action.IsDone());
        var result = await action.RunAsync(new() { AdminPassword = password + "2" }, default);
        Assert.True(result.Ok, result.Detail.In("en"));
        Assert.True(action.IsDone());
        PowerShell.Run("Remove-LocalUser Admin");
    }

    [DeviceFact]
    public async Task Applies_system_settings()
    {
        var action = new SystemSettingsAction(new WindowsHost());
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
