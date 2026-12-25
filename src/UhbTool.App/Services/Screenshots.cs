using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using UhbTool.Core;

namespace UhbTool.App.Services;

/// <summary>Walks through the demo and saves a picture of each screen, so a build can be reviewed without a person.</summary>
public static class Screenshots
{
    public static async Task TakeAsync(MainWindow window, AppServices services, string folder)
    {
        Directory.CreateDirectory(folder);
        foreach (var language in new[] { "ar", "en" })
        {
            Loc.Instance.Set(language);
            window.Model.Redraw();
            window.Model.Group = window.Model.Groups[language == "ar" ? 0 : 2];
            await Until(() => window.Model.Phase == Phase.Review);
            window.Model.ToggleAll();
            await Save(window, "review");

            var run = window.Model.RunAsync(window.Model.Selected, new() { AdminPassword = "demo only" });
            await Until(() => window.Model.Progress > 0.6);
            await Save(window, "running");
            await run;
            window.Scroller.ScrollToTop();
            await Save(window, "done");

            var editor = new Editor(services);
            editor.Loaded += (_, _) =>
            {
                editor.List.SelectedIndex = 6;
                var program = (ProgramEdit)editor.List.SelectedItem;
                program.Arguments = "";
                program.Apply(new(Certainty.Product, "Adobe Acrobat Reader", "/sAll /rs /rps /msi EULA_ACCEPT=YES"));
            };
            await SaveOther(editor, "editor");
            await SaveOther(new Dialog(Loc.Get("disk.title"), Loc.Get("disk.body"), Loc.Get("disk.sizes", 475, 226, 249),
                Loc.Get("disk.confirm"), Loc.Get("disk.skip"), Loc.Get("dialog.cancel")), "disk");

            async Task SaveOther(Window other, string name) { other.Show(); await Save(other, name); other.Close(); }
            async Task Save(Window target, string name)
            {
                await target.Dispatcher.InvokeAsync(() => { }, DispatcherPriority.ContextIdle);
                await Task.Delay(300);
                var content = (FrameworkElement)target.Content;
                var visual = new DrawingVisual();
                var area = new Rect(0, 0, content.ActualWidth, content.ActualHeight);
                using (var draw = visual.RenderOpen())
                {
                    draw.DrawRectangle(target.Background, null, area);
                    // Content is mirrored by its window in Arabic; flip it back for the picture.
                    if (target.FlowDirection == FlowDirection.RightToLeft) draw.PushTransform(new ScaleTransform(-1, 1, area.Width / 2, 0));
                    draw.DrawRectangle(new VisualBrush(content) { Stretch = Stretch.None, ViewboxUnits = BrushMappingMode.Absolute, Viewbox = area }, null, area);
                }
                var bitmap = new RenderTargetBitmap((int)(area.Width * 1.5), (int)(area.Height * 1.5), 144, 144, PixelFormats.Pbgra32);
                bitmap.Render(visual);
                using var file = File.Create(Path.Combine(folder, $"{language}-{name}.png"));
                new PngBitmapEncoder { Frames = { BitmapFrame.Create(bitmap) } }.Save(file);
            }
        }
    }

    private static async Task Until(Func<bool> condition)
    {
        for (var i = 0; !condition(); i++)
        {
            if (i > 600) throw new TimeoutException("The demo did not reach the expected screen.");
            await Task.Delay(100);
        }
    }
}
