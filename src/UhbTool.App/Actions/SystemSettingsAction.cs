using Microsoft.Win32;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Keeps the device awake while plugged in, and sets the taskbar and desktop icons.</summary>
public sealed class SystemSettingsAction(IHost host) : IBuiltInAction
{
    private const string Root = @"HKEY_CURRENT_USER\Software\Microsoft\Windows\CurrentVersion\";
    private const string Icons = Root + @"Explorer\HideDesktopIcons\NewStartPanel";

    private static readonly (string Key, string Name, int Value)[] Values =
    [
        (Root + @"Explorer\Advanced", "TaskbarAl", 0),        // taskbar aligned to the edge
        (Root + "Search", "SearchboxTaskbarMode", 1),         // search as an icon
        (Root + "BackgroundAccessApplications", "GlobalUserDisabled", 1),
        (Root + "BackgroundAccessApplications", "UserDisabled", 1),
        (Icons, "{20D04FE0-3AEA-1069-A2D8-08002B30309D}", 0), // This PC
        (Icons, "{208D2C60-3AEA-1069-A2D7-08002B30309D}", 0), // Network
        (Icons, "{59031a47-3f72-44a7-89c5-5595fe6b30ee}", 0), // User's files
        (Icons, "{5399E694-6CE5-4D6C-8FCE-1D8870FDCBA0}", 0), // Control Panel
    ];

    public bool IsDone() => Values.All(v => Registry.GetValue(v.Key, v.Name, null) is int current && current == v.Value);
    public Msg? Blocker() => null;

    public async Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel)
    {
        // Power first: IsDone only looks at the registry, so a failure here must leave the task open.
        foreach (var option in new[] { "monitor-timeout-ac", "standby-timeout-ac" })
        {
            var code = await host.RunAsync(new("powercfg.exe", $"/change {option} 0", Hidden: true), cancel);
            if (code != 0) return new(false, new("result.exitCode", code));
        }
        foreach (var (key, name, value) in Values) Registry.SetValue(key, name, value, RegistryValueKind.DWord);
        return new(true, new("settings.done"));
    }
}
