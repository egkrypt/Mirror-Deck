using Avalonia.Controls;
using MirrorDeck.Core;
namespace MirrorDeck.Desktop;

public sealed partial class Shell : Window
{
    private readonly ShellModel model;
    public Shell(ShellModel vm, bool smoke, bool minimized)
    {
        model = vm;
        Title = "Mirror Deck";
        Width = 1024;
        Height = 720;
        var list = new StackPanel { Spacing = 8, Margin = new(24) };
        list.Children.Add(new TextBlock { Text = Title, FontSize = 24 });
        foreach (var action in Enum.GetValues<ReceiverAction>().Where(a => a != ReceiverAction.Minimized))
        {
            var button = new Button { Content = action.ToString(), IsEnabled = model.Platform.Available };
            button.Click += async (_, _) => await Receive(action);
            list.Children.Add(button);
        }
        Content = new ScrollViewer { Content = list };
        Opened += async (_, _) =>
        {
            if (smoke) { await Task.Delay(450); Close(); }
            else if (minimized && model.Platform.Available) await Receive(ReceiverAction.Minimized);
        };
    }

    private async Task Receive(ReceiverAction action)
    {
        Hide();
        try { await model.Receive(action); }
        finally { Show(); Activate(); }
    }
}
