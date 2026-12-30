using System.ComponentModel;
using System.Diagnostics;

namespace UhbTool.App;

/// <summary>The programs with a window on the desktop.</summary>
public static class OpenPrograms
{
    private const int SecondsToClose = 10;

    private static readonly HashSet<string> WindowsOwn = new(StringComparer.OrdinalIgnoreCase)
    {
        "explorer", "ApplicationFrameHost", "TextInputHost", "SystemSettings",
        "ShellExperienceHost", "StartMenuExperienceHost", "SearchHost",
    };

    /// <summary>Asks programs to close, as if the user pressed X, and returns the ones still open. Nothing is killed.</summary>
    public static async Task<List<string>> CloseAsync()
    {
        foreach (var program in Find())
        {
            try { program.CloseMainWindow(); }
            catch (Exception e) when (e is InvalidOperationException or Win32Exception) { } // it has just ended
        }

        var left = Find();
        for (var second = 0; second < SecondsToClose && left.Count > 0; second++)
        {
            await Task.Delay(1000);
            left = Find();
        }
        return left.Select(p => p.ProcessName).Distinct().ToList();
    }

    private static List<Process> Find()
    {
        using var me = Process.GetCurrentProcess();
        return Process.GetProcesses()
            .Where(p => p.Id != me.Id && p.SessionId == me.SessionId && !WindowsOwn.Contains(p.ProcessName))
            .Where(p => p.MainWindowHandle != 0 && p.MainWindowTitle != "")
            .ToList();
    }
}
