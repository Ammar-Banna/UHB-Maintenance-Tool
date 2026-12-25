using System.Runtime.InteropServices;

namespace UhbTool.App.Services;

public static class MsiInfo
{
    /// <summary>The product name stored in an .msi, or null.</summary>
    public static string? ProductName(string path)
    {
        try
        {
            dynamic installer = Activator.CreateInstance(Type.GetTypeFromProgID("WindowsInstaller.Installer")!)!;
            var view = installer.OpenDatabase(path, 0).OpenView("SELECT `Value` FROM `Property` WHERE `Property` = 'ProductName'");
            view.Execute();
            var record = view.Fetch();
            string? name = record?.StringData(1);
            view.Close();
            // Released now, because the file stays locked until then.
            GC.Collect();
            GC.WaitForPendingFinalizers();
            return string.IsNullOrWhiteSpace(name) ? null : name;
        }
        catch (Exception e) when (e is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException) { return null; }
    }
}
