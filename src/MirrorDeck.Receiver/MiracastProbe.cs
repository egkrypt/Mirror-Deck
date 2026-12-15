using MirrorDeck.Miracast;

namespace MirrorDeck.App;

internal sealed record MiracastProbe(string Status, string Detail, string Report)
{
    public static MiracastProbe Read()
    {
        var cap = MiracastController.InspectCapability();
        return new(cap.StatusTitle, cap.Detail, cap.DiagnosticReport);
    }

    internal static Task<string> TestSessionAsync() => MiracastController.RunSessionDiagnosticAsync();
}
