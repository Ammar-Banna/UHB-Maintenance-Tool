using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UhbTool.Core;

namespace UhbTool.App;

/// <summary>Walks through the demo and saves a picture of each screen, so a build can be reviewed without a person.</summary>
public static class Screenshots
{
    private const double Scale = 1.5;
    private const int Dpi = 96;
    private static readonly TimeSpan Patience = TimeSpan.FromMinutes(1);

    public static async Task TakeAsync(MainWindow window, AppServices services, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var language in new[] { "ar", "en" })
        {
            Loc.Instance.Set(language);
            string FileFor(string name) => Path.Combine(folder, $"{language}-{name}.png");
            await TakeMainAsync(window, language, FileFor);

            var editor = new Editor(services, window.Model.Group!.Group.Id);
            editor.Show();
            await editor.AddNewFilesAsync();
            await SaveAsync(editor, FileFor("editor"));
            editor.Discard();

            var question = new Question(Loc.Get("disk.title"), Loc.Get("disk.body"), Loc.Get("disk.sizes", 475, 226, 249));
            var dialog = new Dialog(question, Loc.Get("disk.confirm"), Loc.Get("disk.skip"), Loc.Get("dialog.cancel"));
            dialog.Show();
            await SaveAsync(dialog, FileFor("disk"));
            dialog.Close();
        }
    }

    private static async Task TakeMainAsync(MainWindow window, string language, Func<string, string> fileFor)
    {
        var model = window.Model;
        model.Redraw();
        model.Group = model.Groups[language == "ar" ? 0 : 2];
        await UntilAsync(() => model.Phase == Phase.Review);
        await SaveAsync(window, fileFor("review"));

        var run = model.RunAsync(model.Selected, new() { AdminPassword = "demo only" });
        await UntilAsync(() => model.Progress > 0.6);
        await SaveAsync(window, fileFor("running"));
        await run;
        if (!model.InDone) throw new InvalidOperationException(model.Notice);
        window.Scroller.ScrollToTop();
        await SaveAsync(window, fileFor("done"));
    }

    private static async Task SaveAsync(Window window, string path)
    {
        await window.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
        await Task.Delay(300);
        var content = (FrameworkElement)window.Content;
        var area = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
        var picture = new VisualBrush(content) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area };

        var visual = new DrawingVisual();
        using (var draw = visual.RenderOpen())
        {
            draw.DrawRectangle(window.Background, null, area);
            // Content is mirrored by its window in Arabic; flip it back for the picture.
            if (window.FlowDirection == FlowDirection.RightToLeft) draw.PushTransform(new ScaleTransform(-1, 1, area.Width / 2, 0));
            draw.DrawRectangle(picture, null, area);
        }

        var (width, height) = ((int)(area.Width * Scale), (int)(area.Height * Scale));
        var bitmap = new RenderTargetBitmap(width, height, Dpi * Scale, Dpi * Scale, PixelFormats.Pbgra32);
        bitmap.Render(visual);
        using var file = File.Create(path);
        new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } }.Save(file);
    }

    private static async Task UntilAsync(Func<bool> condition)
    {
        for (var end = DateTime.UtcNow + Patience; !condition(); await Task.Delay(100))
            if (DateTime.UtcNow > end) throw new TimeoutException("The demo did not reach the expected screen.");
    }
}
