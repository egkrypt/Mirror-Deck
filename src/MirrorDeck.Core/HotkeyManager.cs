namespace MirrorDeck.Core;

public enum HotkeyAction
{
    ToggleFullscreen,
    MinimizeViewer,
    HideViewer,
    CloseViewer,
    ToggleHeader,
    ToggleFillMode,
    TogglePin,
    RotateView,
    Screenshot,
    ToggleRecording,
    ToggleStats,
    ZoomIn,
    ZoomOut,
    ZoomReset,
    ToggleMute
}

public readonly record struct KeyChord(string Key, bool Ctrl = false, bool Alt = false, bool Shift = false)
{
    public bool IsReserved =>
        (Alt && !Ctrl && !Shift && Key is "F4" or "Tab" or "Esc") ||
        (Ctrl && Alt && !Shift && Key == "Delete");

    public bool IsUnmodifiedPrintable =>
        !Ctrl && !Alt && (
            (Key.Length == 1 && (char.IsAsciiLetterUpper(Key[0]) || char.IsAsciiDigit(Key[0]))) ||
            Key is "Plus" or "Minus" or "Space" or "Enter" or "Backspace" or "Tab");

    public string Format()
    {
        if (string.IsNullOrEmpty(Key)) return string.Empty;
        var parts = new List<string>(4);
        if (Ctrl) parts.Add("Ctrl");
        if (Alt) parts.Add("Alt");
        if (Shift) parts.Add("Shift");
        parts.Add(Key switch
        {
            "Plus" => "+",
            "Minus" => "-",
            _ => Key
        });
        return string.Join("+", parts);
    }

    public override string ToString() => Format();

    public static string? NormalizeKey(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw)) return null;
        string trimmed = raw.Trim();
        string upper = trimmed.ToUpperInvariant();

        switch (upper)
        {
            case "CTRL":
            case "CONTROL":
            case "LEFTCTRL":
            case "RIGHTCTRL":
            case "LCTRL":
            case "RCTRL":
            case "SHIFT":
            case "LEFTSHIFT":
            case "RIGHTSHIFT":
            case "LSHIFT":
            case "RSHIFT":
            case "ALT":
            case "MENU":
            case "LEFTALT":
            case "RIGHTALT":
            case "LALT":
            case "RALT":
            case "LWIN":
            case "RWIN":
            case "WIN":
            case "META":
                return null;
            case "+":
            case "PLUS":
            case "ADD":
            case "OEMPLUS":
                return "Plus";
            case "-":
            case "MINUS":
            case "SUBTRACT":
            case "OEMMINUS":
                return "Minus";
            case "ESC":
            case "ESCAPE":
                return "Esc";
            case "ENTER":
            case "RETURN":
                return "Enter";
            case "SPACE":
                return "Space";
            case "TAB":
                return "Tab";
            case "BACK":
            case "BACKSPACE":
                return "Backspace";
            case "DEL":
            case "DELETE":
                return "Delete";
            case "INS":
            case "INSERT":
                return "Insert";
            case "HOME":
                return "Home";
            case "END":
                return "End";
            case "PAGEUP":
            case "PRIOR":
                return "PageUp";
            case "PAGEDOWN":
            case "NEXT":
                return "PageDown";
            case "UP":
                return "Up";
            case "DOWN":
                return "Down";
            case "LEFT":
                return "Left";
            case "RIGHT":
                return "Right";
        }

        if (upper.Length == 1 && (char.IsAsciiLetterUpper(upper[0]) || char.IsAsciiDigit(upper[0])))
            return upper;

        if (upper.Length == 2 && upper[0] == 'D' && char.IsAsciiDigit(upper[1]))
            return upper[1].ToString();

        if (upper.Length == 7 && upper.StartsWith("NUMPAD", StringComparison.Ordinal) && char.IsAsciiDigit(upper[6]))
            return upper[6].ToString();

        if (upper.StartsWith('F') && int.TryParse(upper[1..], out int fn) && fn is >= 1 and <= 12)
            return $"F{fn}";

        return null;
    }

    public static bool TryParse(string? text, out KeyChord chord)
    {
        chord = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        string raw = text.Trim();
        bool trailingPlus = raw == "+" || raw.EndsWith("++", StringComparison.Ordinal);
        string prefix = trailingPlus
            ? (raw == "+" ? "" : raw[..^2])
            : raw;

        bool ctrl = false, alt = false, shift = false;
        string? primary = trailingPlus ? "Plus" : null;

        if (!string.IsNullOrEmpty(prefix))
        {
            string[] tokens = prefix.Split('+', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            for (int i = 0; i < tokens.Length; i++)
            {
                string upper = tokens[i].ToUpperInvariant();
                bool isLast = !trailingPlus && i == tokens.Length - 1;
                if (!isLast)
                {
                    switch (upper)
                    {
                        case "CTRL" or "CONTROL": ctrl = true; continue;
                        case "ALT": alt = true; continue;
                        case "SHIFT": shift = true; continue;
                        default: return false;
                    }
                }
                primary = NormalizeKey(tokens[i]);
            }
        }

        if (primary == null) return false;
        var candidate = new KeyChord(primary, ctrl, alt, shift);
        if (candidate.IsReserved) return false;
        chord = candidate;
        return true;
    }
}

public sealed record HotkeyBinding(HotkeyAction Action, string Label, KeyChord Chord, KeyChord DefaultChord);

public sealed record HotkeyBindResult(bool Succeeded, HotkeyAction? ConflictAction = null, string? Error = null);

public sealed class HotkeyRegistry
{
    private static readonly (HotkeyAction Action, string Label, KeyChord Default)[] Defaults =
    [
        (HotkeyAction.ToggleFullscreen, "Fullscreen", new("F11")),
        (HotkeyAction.MinimizeViewer, "Minimize window", new("M", Ctrl: true)),
        (HotkeyAction.HideViewer, "Hide window", new("H", Ctrl: true)),
        (HotkeyAction.CloseViewer, "Close connection", new("W", Ctrl: true)),
        (HotkeyAction.ToggleHeader, "Show or hide header", new("H")),
        (HotkeyAction.ToggleFillMode, "Fit / Fill / Stretch", new("F", Ctrl: true)),
        (HotkeyAction.TogglePin, "Always on top", new("T", Ctrl: true)),
        (HotkeyAction.RotateView, "Rotate 90°", new("R", Ctrl: true)),
        (HotkeyAction.Screenshot, "Take screenshot", new("S", Ctrl: true)),
        (HotkeyAction.ToggleRecording, "Start or stop recording", new("R", Ctrl: true, Shift: true)),
        (HotkeyAction.ToggleStats, "Toggle stats overlay", new("I", Ctrl: true)),
        (HotkeyAction.ZoomIn, "Zoom in", new("Plus", Ctrl: true)),
        (HotkeyAction.ZoomOut, "Zoom out", new("Minus", Ctrl: true)),
        (HotkeyAction.ZoomReset, "Reset zoom", new("0", Ctrl: true)),
        (HotkeyAction.ToggleMute, "Mute or unmute audio", new("M", Ctrl: true, Shift: true))
    ];

    private readonly Dictionary<HotkeyAction, KeyChord> bindings = new();

    public HotkeyRegistry(IReadOnlyDictionary<string, string>? overrides = null)
    {
        ResetAll();
        if (overrides == null) return;

        foreach (var (name, chordText) in overrides)
        {
            if (Enum.TryParse<HotkeyAction>(name, ignoreCase: true, out var action) &&
                KeyChord.TryParse(chordText, out var chord))
            {
                _ = TryRebind(action, chord);
            }
        }
    }

    public IReadOnlyList<HotkeyBinding> All => Defaults
        .Select(d => new HotkeyBinding(d.Action, d.Label, bindings[d.Action], d.Default))
        .ToArray();

    public KeyChord Get(HotkeyAction action) => bindings[action];

    public string Format(HotkeyAction action) => bindings[action].Format();

    public static string LabelOf(HotkeyAction action) =>
        Defaults.First(d => d.Action == action).Label;

    public HotkeyAction? Match(KeyChord chord, bool isFullscreen = false, bool controllingDevice = false)
    {
        if (string.IsNullOrEmpty(chord.Key)) return null;
        if (isFullscreen && chord == new KeyChord("Esc"))
            return HotkeyAction.ToggleFullscreen;
        if (controllingDevice && chord.IsUnmodifiedPrintable)
            return null;

        foreach (var (action, bound) in bindings)
        {
            if (bound == chord) return action;
        }
        return null;
    }

    public HotkeyAction? FindConflict(HotkeyAction target, KeyChord candidate)
    {
        foreach (var (action, bound) in bindings)
        {
            if (action != target && bound == candidate)
                return action;
        }
        return null;
    }

    public HotkeyBindResult TryRebind(HotkeyAction action, KeyChord candidate)
    {
        if (string.IsNullOrEmpty(candidate.Key))
            return new(false, Error: "Invalid key.");
        if (candidate.IsReserved)
            return new(false, Error: "Reserved system shortcut.");
        if (FindConflict(action, candidate) is { } conflict)
            return new(false, ConflictAction: conflict, Error: $"Already used by {LabelOf(conflict)}.");

        bindings[action] = candidate;
        return new(true);
    }

    public void Reset(HotkeyAction action)
    {
        var def = Defaults.First(d => d.Action == action).Default;
        if (FindConflict(action, def) is { } other)
        {
            // Restore default cleanly by shifting conflicting binding back to its own default if needed.
            var otherDef = Defaults.First(d => d.Action == other).Default;
            if (otherDef != def) bindings[other] = otherDef;
        }
        bindings[action] = def;
    }

    public void ResetAll()
    {
        foreach (var (action, _, def) in Defaults)
            bindings[action] = def;
    }

    public Dictionary<string, string> ExportOverrides()
    {
        var map = new Dictionary<string, string>(StringComparer.Ordinal);
        foreach (var (action, _, def) in Defaults)
        {
            if (bindings[action] != def)
                map[action.ToString()] = bindings[action].Format();
        }
        return map;
    }
}
