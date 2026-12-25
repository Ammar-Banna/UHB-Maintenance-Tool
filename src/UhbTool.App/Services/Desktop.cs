using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace UhbTool.App.Services;

public static partial class Desktop
{
    private static readonly HashSet<string> WindowsOwn = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ApplicationFrameHost", "TextInputHost", "SystemSettings", "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
    };

    private static List<Process> OpenPrograms()
    {
        using var me = Process.GetCurrentProcess();
        return Process.GetProcesses()
            .Where(p => p.Id != me.Id && p.SessionId == me.SessionId && !WindowsOwn.Contains(p.ProcessName) && p.MainWindowHandle != 0 && p.MainWindowTitle != "")
            .ToList();
    }

    /// <summary>Asks programs to close, as if the user pressed X, and returns the ones still open. Nothing is killed.</summary>
    public static async Task<List<string>> ClosePrograms()
    {
        foreach (var p in OpenPrograms())
            try { p.CloseMainWindow(); } catch (Exception e) when (e is InvalidOperationException or Win32Exception) { }

        var left = OpenPrograms();
        for (var i = 0; i < 10 && left.Count > 0; i++)
        {
            await Task.Delay(1000);
            left = OpenPrograms();
        }
        return left.Select(p => p.ProcessName).Distinct().ToList();
    }

    public static void Restart()
    {
        using var process = Process.Start(new ProcessStartInfo("shutdown.exe", "/r /t 3") { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit();
        if (process.ExitCode != 0) throw new Win32Exception(process.ExitCode);
    }

    /// <summary>The account signed in to this session, when the tool was started with another one; otherwise null.</summary>
    public static string? OtherSignedInUser()
    {
        using var me = Process.GetCurrentProcess();
        var (user, domain) = (Query(5), Query(7));
        var same = user.Equals(Environment.UserName, StringComparison.OrdinalIgnoreCase) && domain.Equals(Environment.UserDomainName, StringComparison.OrdinalIgnoreCase);
        return user == "" || same ? null : user;

        string Query(int what)
        {
            if (!WTSQuerySessionInformationW(0, me.SessionId, what, out var text, out _)) return "";
            try { return Marshal.PtrToStringUni(text) ?? ""; } finally { WTSFreeMemory(text); }
        }
    }

    [LibraryImport("wtsapi32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool WTSQuerySessionInformationW(nint server, int session, int what, out nint text, out int bytes);

    [LibraryImport("wtsapi32.dll")]
    private static partial void WTSFreeMemory(nint memory);

    /// <summary>Stops the device from sleeping while it is being set up.</summary>
    public static void KeepAwake(bool on) => SetThreadExecutionState(on ? 0x80000003 : 0x80000000);

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);
}
