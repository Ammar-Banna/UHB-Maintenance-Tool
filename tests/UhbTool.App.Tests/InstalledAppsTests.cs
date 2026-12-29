using Microsoft.Win32;
using UhbTool.App;

/// <summary>Registers programs the way installers do, and checks what the tool would remember.</summary>
public sealed class InstalledAppsTests
{
    private const string UninstallKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\uhb-test-";

    private static string? Learned(string name, string? folder)
    {
        var findNew = InstalledApps.Watch("Campus App");
        var key = UninstallKey + Guid.NewGuid().ToString("N");
        using (var entry = Registry.CurrentUser.CreateSubKey(key))
        {
            entry.SetValue("DisplayName", name);
            if (folder is not null) entry.SetValue("InstallLocation", folder);
        }
        try { return findNew()?.VerifyPath; }
        finally { Registry.CurrentUser.DeleteSubKeyTree(key); }
    }

    [Theory]
    [InlineData(@"C:\")]
    [InlineData(@"C:\Program Files\")]
    [InlineData(@"C:\Program Files (x86)")]
    [InlineData(@"C:\ProgramData")]
    [InlineData(@"C:\Users")]
    [InlineData(null)]
    public void A_shared_folder_proves_nothing(string? folder) => Assert.Equal("app:Campus App *", Learned("Campus App 3.1", folder));

    [Fact]
    public void Remembers_the_folder_of_the_program() =>
        Assert.Equal(@"%ProgramFiles%\Common Files\System", Learned("Campus App 3.1", @"C:\Program Files\Common Files\System\"));

    [Fact]
    public void Ignores_a_component_installed_along() => Assert.Null(Learned("Microsoft Visual C++ 2022 Redistributable", null));
}
