namespace UhbTool.Core;

/// <summary>Lets the technician stop a run.</summary>
public sealed class RunControl
{
    private readonly CancellationTokenSource _abort = new();

    public bool StopAfterCurrent { get; private set; }
    public CancellationToken Abort => _abort.Token;

    /// <summary>Lets the current task finish, then stops.</summary>
    public void Stop() => StopAfterCurrent = true;

    /// <summary>Ends the current installer too.</summary>
    public void StopNow()
    {
        StopAfterCurrent = true;
        _abort.Cancel();
    }
}
