using UhbTool.Core;

namespace UhbTool.App;

/// <summary>A built-in task that only pretends.</summary>
public sealed class DemoAction(DemoHost host, Msg done, Msg? blocker = null) : IBuiltInAction
{
    private bool _done;

    public bool IsDone() => _done;
    public Msg? Blocker() => blocker;

    public async Task<ActionResult> RunAsync(RunInputs inputs, CancellationToken cancel)
    {
        await Task.Delay(host.Pace, cancel);
        _done = true;
        return new(true, done);
    }
}
