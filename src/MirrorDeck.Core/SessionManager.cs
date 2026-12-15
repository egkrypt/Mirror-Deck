namespace MirrorDeck.Core;

public enum SessionKind { AirPlay, Miracast, Android, Headset, Hdmi }
public enum SessionState { Starting, Connected, Stopping }
public enum RecordingState { Off, Requested, Active }

public sealed record SessionOptions(bool Control = false, bool Muted = false, float Volume = 1,
    int Rotation = 0, bool Streaming = false);

public sealed record SessionInfo(Guid RunId, string DeviceId, SessionKind Kind, string Name,
    SessionState State, SessionOptions Options, RecordingState Recording);

// One foreground cast until the receivers can route events to multiple clients.
// UI objects stay on their owning dispatcher. Other threads may read the snapshot.
public sealed class SessionManager
{
    private readonly Lock gate = new();
    private SessionInfo? current;
    public SessionInfo? Current { get { lock (gate) return current; } }

    public Session<TWindow>? TryStart<TWindow>(string deviceId, SessionKind kind, string name,
        SessionOptions options, bool record = false) where TWindow : class
    {
        lock (gate)
        {
            if (current != null) return null;
            current = new(Guid.NewGuid(), deviceId, kind, name, SessionState.Starting, options,
                record ? RecordingState.Requested : RecordingState.Off);
            return new Session<TWindow>(this, current.RunId);
        }
    }

    internal void Update(Guid runId, Func<SessionInfo, SessionInfo?> change)
    {
        lock (gate)
            if (current?.RunId == runId) current = change(current);
    }
}

public sealed class Session<TWindow> : IDisposable where TWindow : class
{
    private readonly SessionManager owner;
    private readonly Guid runId;
    private readonly CancellationTokenSource stop = new();

    internal Session(SessionManager owner, Guid runId)
    {
        this.owner = owner;
        this.runId = runId;
        Token = stop.Token;
    }

    public CancellationToken Token { get; }
    public TWindow? Window { get; set; }
    public bool IsCurrent => owner.Current is { State: SessionState.Starting or SessionState.Connected } s && s.RunId == runId;

    public void Connected() => owner.Update(runId, s =>
        s.State == SessionState.Starting ? s with { State = SessionState.Connected } : s);

    public void RecordingChanged(bool active) => owner.Update(runId, s =>
        s with { Recording = active ? RecordingState.Active : RecordingState.Off });

    public void AudioChanged(bool muted, float volume) => owner.Update(runId, s =>
        s with { Options = s.Options with { Muted = muted, Volume = volume } });

    public void Rotated(int degrees) => owner.Update(runId, s =>
        s with { Options = s.Options with { Rotation = degrees } });

    public void CleanFeedChanged(bool active) => owner.Update(runId, s =>
        s with { Options = s.Options with { Streaming = active } });

    // Lifecycle methods run on the owning UI thread. Cancellation callbacks may re-enter.
    public void Stop()
    {
        if (!IsCurrent) return;
        owner.Update(runId, s => s with { State = SessionState.Stopping });
        stop.Cancel();
    }

    public void Dispose()
    {
        try { Stop(); }
        finally
        {
            Window = null;
            owner.Update(runId, _ => null);
            stop.Dispose();
        }
    }
}
