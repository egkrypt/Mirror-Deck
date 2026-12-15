using MirrorDeck.Core;

internal static class SessionTests
{
    public static void Run()
    {
        static void Check(bool ok, string reason)
        {
            if (!ok) throw new InvalidOperationException(reason);
        }

        var manager = new SessionManager();
        Session<object>?[] attempts = new Session<object>[32];
        Parallel.For(0, attempts.Length, i =>
            attempts[i] = manager.TryStart<object>("same-id", SessionKind.Android, "Test", new(Control: true), true));
        var first = attempts.Single(x => x != null)!;
        var firstId = manager.Current!.RunId;
        Check(manager.Current is { State: SessionState.Starting, Recording: RecordingState.Requested }, "Premature connection");
        first.Window = new();
        first.Connected();
        first.AudioChanged(true, .4f);
        first.Rotated(90);
        first.RecordingChanged(true);
        Check(manager.Current is { State: SessionState.Connected, Recording: RecordingState.Active,
            Options: { Control: true, Muted: true, Volume: .4f, Rotation: 90 } }, "Session state lost");
        Check(manager.TryStart<object>("same-id", SessionKind.Android, "Dup", new()) == null, "Duplicate device accepted");
        Check(manager.TryStart<object>("same-id", SessionKind.Headset, "DupVR", new()) == null, "Same ADB serial opened in Android and VR");

        using (var secondAndroid = manager.TryStart<object>("second-android", SessionKind.Android, "Pixel", new())
            ?? throw new InvalidOperationException("Concurrent Android rejected"))
        using (var airplay = manager.TryStart<object>("airplay-1", SessionKind.AirPlay, "iPhone", new())
            ?? throw new InvalidOperationException("Concurrent AirPlay rejected"))
        {
            Check(manager.Count == 3 && manager.Active.Count == 3, "Active session count mismatch");
            Check(manager.TryStart<object>("miracast-1", SessionKind.Miracast, "Galaxy", new()) == null, "AirPlay and Miracast allowed simultaneously");
            secondAndroid.Connected();
            airplay.Connected();
            Check(manager.Get(secondAndroid.RunId)?.State == SessionState.Connected, "Secondary session state missing");
        }
        Check(manager.Count == 1 && manager.Current?.RunId == firstId, "Concurrent teardown broke primary session");
        int stops = 0;
        using var registration = first.Token.Register(() => { stops++; first.Stop(); });
        first.Stop();
        first.Connected();
        Check(!first.IsCurrent && manager.Current?.State == SessionState.Stopping && stops == 1, "Re-entrant stop");
        Check(manager.TryStart<object>("same-id", SessionKind.Android, "Test", new()) == null, "Busy during teardown");
        first.Dispose();
        Check(first.Window == null && manager.Current == null, "Leaked window");
        using (var next = manager.TryStart<object>("same-id", SessionKind.Android, "Test", new())!)
        {
            first.AudioChanged(true, 0);
            first.Rotated(270);
            first.Connected();
            first.RecordingChanged(true);
            first.Dispose();
            Check(next.IsCurrent && manager.Current is { State: SessionState.Starting, Recording: RecordingState.Off,
                Options: { Muted: false, Rotation: 0, Control: false } } && manager.Current.RunId != firstId,
                "Old callback affected new connection");
        }
        foreach (var kind in Enum.GetValues<SessionKind>())
        {
            using var cast = manager.TryStart<object>("id", kind, "Test", new());
            Check(cast != null && manager.Current?.Kind == kind, "Session remained reserved");
        }
        Console.WriteLine("Session contention, cancellation, late events and reconnect passed.");
    }
}
