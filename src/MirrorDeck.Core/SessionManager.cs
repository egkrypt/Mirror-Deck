namespace MirrorDeck.Core;

public enum SessionKind { AirPlay, Miracast, Android, Headset, Hdmi }
public enum ViewerCommand { Visibility, Fullscreen, Screenshot, Recording, Rotate, Mute, CleanFeed, Disconnect }
public enum SessionState { Starting, Connected, Stopping }
public enum RecordingState { Off, Requested, Active }

public sealed record SessionOptions(bool Control = false, bool Muted = false, float Volume = 1,
    int Rotation = 0, bool Streaming = false, QualityPreset Quality = QualityPreset.Balanced,
    AndroidAudioMode AudioMode = AndroidAudioMode.DeviceOutput, string? RecordingPath = null);

public sealed record SessionInfo(Guid RunId, string DeviceId, SessionKind Kind, string Name,
    SessionState State, SessionOptions Options, RecordingState Recording);

// Concurrent session registry: allows multiple Android/VR casts plus a single
// AirPlay/Miracast receiver session. UI objects stay on their owning dispatcher.
public sealed class SessionManager
{
    private readonly Lock gate = new();
    private readonly List<SessionInfo> active = [];

    public event Action? Changed;

    public SessionInfo? Current
    {
        get { lock (gate) return active.Count > 0 ? active[^1] : null; }
    }

    public IReadOnlyList<SessionInfo> Active
    {
        get { lock (gate) return active.ToArray(); }
    }

    public int Count
    {
        get { lock (gate) return active.Count; }
    }

    public SessionInfo? Get(Guid runId)
    {
        lock (gate)
            return active.FirstOrDefault(s => s.RunId == runId);
    }

    public SessionInfo? FindByDevice(string deviceId)
    {
        lock (gate)
            return active.FirstOrDefault(s => string.Equals(s.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase));
    }

    public Session<TWindow>? TryStart<TWindow>(string deviceId, SessionKind kind, string name,
        SessionOptions options, bool record = false) where TWindow : class
    {
        SessionInfo created;
        lock (gate)
        {
            if (kind is SessionKind.AirPlay or SessionKind.Miracast &&
                active.Any(s => s.Kind is SessionKind.AirPlay or SessionKind.Miracast))
                return null;

            if (active.Any(s =>
                string.Equals(s.DeviceId, deviceId, StringComparison.OrdinalIgnoreCase) &&
                (s.Kind == kind || (IsAdbKind(s.Kind) && IsAdbKind(kind)))))
                return null;

            created = new(Guid.NewGuid(), deviceId, kind, name, SessionState.Starting, options,
                record ? RecordingState.Requested : RecordingState.Off);
            active.Add(created);
        }
        Changed?.Invoke();
        return new Session<TWindow>(this, created.RunId);
    }

    internal void Update(Guid runId, Func<SessionInfo, SessionInfo?> change)
    {
        bool changed = false;
        lock (gate)
        {
            int idx = active.FindIndex(s => s.RunId == runId);
            if (idx < 0) return;
            var next = change(active[idx]);
            if (next == null) active.RemoveAt(idx);
            else active[idx] = next;
            changed = true;
        }
        if (changed) Changed?.Invoke();
    }

    private static bool IsAdbKind(SessionKind kind) =>
        kind is SessionKind.Android or SessionKind.Headset;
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

    public Guid RunId => runId;
    public CancellationToken Token { get; }
    public TWindow? Window { get; set; }
    public SessionInfo? Info => owner.Get(runId);
    public bool IsCurrent => owner.Get(runId) is { State: SessionState.Starting or SessionState.Connected };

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

    public void UpdateOptions(Func<SessionOptions, SessionOptions> change) =>
        owner.Update(runId, s => s with { Options = change(s.Options) });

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
