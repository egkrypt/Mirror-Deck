namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private async void FixConnection(bool android)
    {
        var status = Label(T("Checking"));
        var panel = Stack(status);
        if (android)
        {
            panel.Children.Add(Label(state.Text ?? T("DeviceWaiting")));
            panel.Children.Add(Label(T("UsbAdvice")));
            panel.Children.Add(ActionButton(T("Retry"), () => { CloseDetails(); _ = Scan(); }));
            panel.Children.Add(ActionButton(T("Tools"), () => Go("Settings")));
        }
        else if (Platform.Available)
        {
            panel.Children.Add(Label(appleDetail ?? T(appleState)));
            panel.Children.Add(Label(T("DiscoveryHint")));
            if (!AppleOn) panel.Children.Add(ActionButton(T("Retry"), () => _ = Receive(ReceiverAction.AirPlay)));
            panel.Children.Add(ActionButton(T("ReceiverSetup"), () => { CloseDetails(); _ = Receive(ReceiverAction.Advanced); }));
        }
        panel.Children.Add(Label(T("LanAdvice")));
        Details(T("Fix"), panel);
        if (!Platform.CustomTitleBar) { status.Text = T("LinuxNetwork"); return; }
        try
        {
            var lan = await Task.Run(() => NetworkDiagnostics.Inspect(smart == true, false))
                .WaitAsync(TimeSpan.FromSeconds(8), lifetime.Token);
            status.Text = T(lan.HasActiveLan && !lan.IsPublicNetworkProfile ? "LanReady" : "PrivateRequired");
            foreach (var issue in lan.Issues)
                panel.Children.Add(Label(issue.Title + " · " + issue.Detail));
        }
        catch { status.Text = T("ReceiverTimeout"); }
    }
}
