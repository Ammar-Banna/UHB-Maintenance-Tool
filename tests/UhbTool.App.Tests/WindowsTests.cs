using System.Diagnostics;
using System.IO;
using System.IO.Compression;
using UhbTool.App;
using UhbTool.Core;
using Xunit.Abstractions;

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
    public async Task A_newer_zip_replaces_the_files_of_an_older_one()
    {
        var target = Path.Combine(_dir, "out");
        foreach (var version in new[] { "1", "2" })
        {
            var zip = Path.Combine(_dir, version + ".zip");
            using (var archive = ZipFile.Open(zip, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("app/bin/app.txt").Open())) writer.Write(version);
            await _host.ExtractZipAsync(zip, target, default);
        }
        Assert.Equal("2", File.ReadAllText(Path.Combine(target, "app", "bin", "app.txt")));
    }

    [Fact]
    public void Checks_paths_and_store_apps()
    {
        Assert.True(_host.IsPresent(@"%SystemRoot%\System32"));
        Assert.False(_host.IsPresent("appx:NoSuchApp12345"));
        Assert.True(_host.IsPresent(@"%SystemRoot%\Sys*32\cmd.exe"));
    }

    [Fact]
    public void The_same_account_is_not_reported_as_another_user() => Assert.Null(SignedInUser.IfOther());

    [Fact]
    public void Reads_the_device_for_the_log()
    {
        var device = DeviceReader.Read();
        output.WriteLine($"DEVICE {device}");
        Assert.Equal(Environment.MachineName, device.Name);
        Assert.NotEqual("", device.Model);
    }

    [Fact]
    public void Reads_what_the_boot_logo_depends_on()
    {
        output.WriteLine($"BITLOCKER {BootLogoAction.BitLockerProblem()?.In("en") ?? "off"}");
        Assert.NotEqual("bootlogo.bitlockerUnknown", BootLogoAction.BitLockerProblem()?.Key);
        Assert.False(BootLogoAction.IsInBootList());
    }

    [Fact]
    public void Knows_which_passwords_windows_accepts()
    {
        output.WriteLine($"POLICY 1: {PasswordPolicy.Accepts("Admin", "1")}");
        Assert.True(PasswordPolicy.Accepts("Admin", "T3st!" + Guid.NewGuid().ToString("N")));
    }

    [Fact]
    public void PowerShell_stops_at_its_limit() =>
        Assert.Throws<InvalidOperationException>(() => PowerShell.Run("Start-Sleep 60", TimeSpan.FromSeconds(3)));

    [Fact]
    public void PowerShell_errors_carry_their_message()
    {
        Assert.Equal("مرحبا", PowerShell.Run("'مرحبا'"));
        Assert.Contains("boom", Assert.Throws<InvalidOperationException>(() => PowerShell.Run("throw 'boom'")).Message);
    }
}
