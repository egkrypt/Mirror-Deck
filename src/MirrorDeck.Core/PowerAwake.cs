namespace MirrorDeck.Core;

/// <summary>
/// Tracks active session count and user opt-in to invoke the OS sleep-prevention hook only on state transitions.
/// </summary>
public sealed class PowerAwakeGuard(Action<bool> setAwake) : IDisposable
{
    private readonly Lock gate = new();
    private bool enabled;
    private int activeSessions;
    private bool currentlyAwake;
    private bool disposed;

    public bool IsAwake
    {
        get { lock (gate) return currentlyAwake; }
    }

    public void SetEnabled(bool value)
    {
        lock (gate)
        {
            enabled = value;
            SyncLocked();
        }
    }

    public void SetActiveSessions(int count)
    {
        lock (gate)
        {
            activeSessions = Math.Max(0, count);
            SyncLocked();
        }
    }

    public void Dispose()
    {
        bool shouldClear = false;
        lock (gate)
        {
            if (disposed) return;
            disposed = true;
            if (currentlyAwake)
            {
                currentlyAwake = false;
                shouldClear = true;
            }
        }
        if (shouldClear) setAwake(false);
    }

    private void SyncLocked()
    {
        if (disposed) return;
        bool want = enabled && activeSessions > 0;
        if (want == currentlyAwake) return;
        currentlyAwake = want;
        setAwake(want);
    }
}
