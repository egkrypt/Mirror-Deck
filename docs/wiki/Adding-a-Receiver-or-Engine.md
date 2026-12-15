# Adding a Receiver or Engine

1. **Define a `SessionKind` (`src/MirrorDeck.Core/SessionManager.cs`):**
   - Register every active stream with `SessionManager.TryStart<TWindow>(...)` so **Keep PC Awake**, the **System Tray**, and the **Session Grid** track it uniformly.
   - Ensure `TryStart` enforces concurrency rules cleanly (rejecting conflicting device IDs or shared hardware slots).
2. **Respect Native / Process Isolation:**
   - External tools (`scrcpy`-like CLI processes) should launch through `ProcessRunner` / `ChildJob.Start` so no orphan child processes survive app exit.
   - Native C++/COM codecs or hardware pipelines belong inside `MirrorDeck.Engine` (`EngineProtocol` pipe) or a dedicated assembly (`MirrorDeck.Miracast`) so crashes never bring down the shell.
3. **Respect Clean Feed (`V4`) & Theme Tokens (`A3`/`C6`):**
   - New receivers should reuse `CleanFeedOptions` / `CleanFeedWindow` and `ThemeManager` resources rather than inventing separate window chrome.
4. **Verify Lifecycle:** Add session lifecycle & contention tests in `tests/MirrorDeck.Core.Tests/SessionTests.cs` and clean shutdown tests in `tests/MirrorDeck.App.Tests`.
