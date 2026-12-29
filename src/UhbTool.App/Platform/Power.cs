using System.ComponentModel;
using System.Diagnostics;
using System.Runtime.InteropServices;

namespace UhbTool.App;

public static partial class Power
{
    // ES_CONTINUOUS, alone or with ES_SYSTEM_REQUIRED and ES_DISPLAY_REQUIRED.
    private const uint Normal = 0x80000000, Awake = 0x80000003;

    /// <summary>Stops the device from sleeping while it is being set up.</summary>
    public static void KeepAwake(bool on) => SetThreadExecutionState(on ? Awake : Normal);

    public static void Restart()
    {
        using var process = Process.Start(
            new ProcessStartInfo("shutdown.exe", "/r /t 3") { UseShellExecute = false, CreateNoWindow = true })!;
        process.WaitForExit();
        if (process.ExitCode != 0) throw new Win32Exception(process.ExitCode);
    }

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint flags);
}
