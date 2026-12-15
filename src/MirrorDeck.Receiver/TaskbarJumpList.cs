using System.Windows.Shell;

namespace MirrorDeck.App;

public static class TaskbarJumpList
{
    public static bool Register(string? exePath)
    {
        if (string.IsNullOrWhiteSpace(exePath)) return false;
        try
        {
            var list = new JumpList();
            list.JumpItems.Add(CreateTask("Toggle AirPlay", "--toggle-airplay", "Start or stop the AirPlay receiver", exePath));
            list.JumpItems.Add(CreateTask("Fix connection", "--fix-connection", "Run connection diagnostics", exePath));
            list.JumpItems.Add(CreateTask("Open recordings", "--recordings", "Open saved recordings folder", exePath));
            list.JumpItems.Add(CreateTask("Settings", "--settings", "Open Mirror Deck settings", exePath));
            list.Apply();
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static JumpTask CreateTask(string title, string arguments, string description, string exePath) => new()
    {
        CustomCategory = "Tasks",
        Title = title,
        Arguments = arguments,
        Description = description,
        ApplicationPath = exePath,
        IconResourcePath = exePath
    };
}
