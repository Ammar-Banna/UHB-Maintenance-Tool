using System.Windows.Threading;
using UhbTool.App;
using UhbTool.Core;

public sealed class InterfaceTests
{
    /// <summary>Runs on a thread with a message loop, as the interface does.</summary>
    private static void OnInterfaceThread(Func<Task> test)
    {
        Exception? problem = null;
        var thread = new Thread(() =>
        {
            SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.InvokeAsync(async () =>
            {
                try { await test(); }
                catch (Exception e) { problem = e; }
                frame.Continue = false;
            });
            Dispatcher.PushFrame(frame);
        });
        thread.SetApartmentState(ApartmentState.STA);
        thread.Start();
        Assert.True(thread.Join(TimeSpan.FromMinutes(1)), "The interface did not finish.");
        if (problem is not null) throw new InvalidOperationException(problem.Message, problem);
    }

    [Fact]
    public void An_unexpected_error_does_not_leave_the_tool_stuck() => OnInterfaceThread(async () =>
    {
        using var services = new AppServices(demo: true);
        var model = new MainViewModel(services); // no group was chosen, so finishing the run fails
        var program = services.Catalog.Programs.First(p => p.Action == "desktop");
        await model.RunAsync([program], new());
        Assert.True(model.Idle);
        Assert.NotEqual("", model.Notice);
    });

    [Fact]
    public void A_run_is_logged_with_what_was_left_out() => OnInterfaceThread(async () =>
    {
        using var services = new AppServices(demo: true);
        var model = new MainViewModel(services);
        model.Group = model.Groups[0];
        while (model.Phase != Phase.Review) await Task.Delay(50);
        var program = model.Selected.First(p => p.Action == "desktop");
        await model.RunAsync([program], new());

        Assert.True(model.InDone, model.Notice);
        var entry = Assert.Single(services.Log.Read());
        Assert.Equal(["desktop-cleanup"], entry.Tasks.Select(t => t.Id));
        Assert.Contains(entry.Others, t => t is { Id: "microsoft-office", Outcome: Outcome.NotRun });
        Assert.Contains(entry.Others, t => t is { Id: "google-chrome", Outcome: Outcome.Skipped });
        Assert.DoesNotContain(entry.Others, t => t.Id is "shrink-disk" or "boot-logo"); // optional
        Assert.False(DeviceSummary.FromLog([entry])[0].IsComplete);
    });
}
