using System.Runtime.InteropServices;

namespace MirrorDeck.Platform.Windows;

/// <summary>
/// Windows sleep-prevention wrapper using SetThreadExecutionState.
/// </summary>
public static partial class PowerAwakeWindows
{
    private const uint EsSystemRequired = 0x00000001;
    private const uint EsDisplayRequired = 0x00000002;
    private const uint EsContinuous = 0x80000000;

    [LibraryImport("kernel32.dll")]
    private static partial uint SetThreadExecutionState(uint esFlags);

    public static void SetKeepAwake(bool keepAwake)
    {
        uint flags = keepAwake
            ? EsContinuous | EsSystemRequired | EsDisplayRequired
            : EsContinuous;
        _ = SetThreadExecutionState(flags);
    }
}
