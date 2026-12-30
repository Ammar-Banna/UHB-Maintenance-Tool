using System.IO;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Swaps the three Google Docs shortcuts for one Drive shortcut.</summary>
public sealed class DesktopAction : IBuiltInAction
{
    private static readonly string[] Unwanted = ["Google Docs.lnk", "Google Sheets.lnk", "Google Slides.lnk"];
    private const string Wanted = "Google Drive.lnk";

    public bool IsDone() => false;
    public Msg? Blocker() => null;

    public Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel) => Task.Run(() =>
    {
        var desktop = Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory);
        foreach (var shortcut in Unwanted) File.Delete(Path.Combine(desktop, shortcut));

        var drive = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.CommonPrograms), Wanted);
        if (File.Exists(drive)) File.Copy(drive, Path.Combine(desktop, Wanted), overwrite: true);
        return new ActionResult(true, new("desktop.done"));
    }, cancel);
}
