namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private readonly IUpdateService updates = new UpdateService();

    private Control UpdatePanel(bool checkNow = false)
    {
        var autoCheck = Toggle("AutoCheckUpdates", Settings.AutoCheckUpdates);
        autoCheck.IsCheckedChanged += (_, _) =>
        {
            Settings.AutoCheckUpdates = autoCheck.IsChecked == true;
            Settings.UpdateCheckPrompted = true;
            TrySave();
        };
        var beta = Toggle("BetaOptIn", Settings.BetaUpdates);
        beta.IsCheckedChanged += (_, _) => { Settings.BetaUpdates = beta.IsChecked == true; TrySave(); };
        var result = Stack();
        Button? check = null;
        async Task CheckAsync()
        {
            result.Children.Clear();
            result.Children.Add(Label(T("Checking")));
            check!.IsEnabled = beta.IsEnabled = false;
            try
            {
                var release = await updates.Check(Settings.BetaUpdates, lifetime.Token);
                result.Children.Clear();
                if (release == null) { result.Children.Add(Label(T("UpToDate"))); return; }
                result.Children.Add(ActionButton(T("ReleasePage", release.Tag), () => Link(release.Page)));
                if (Platform.CustomTitleBar && release.Setup != null)
                {
                    var download = ActionButton(T("GetUpdate"), () => _ = Operation(async () =>
                    {
                        string setup = await updates.Download(release, Platform.DataPath, lifetime.Token);
                        Details(T("Updates"), Stack(Label(T("Verified", setup)), ActionButton(T("ShowDownload"),
                            () => Link(Path.GetDirectoryName(setup)!))));
                    }));
                    result.Children.Add(download);
                }
            }
            catch { result.Children.Clear(); result.Children.Add(Label(T("UpdateFailed"))); }
            finally { check!.IsEnabled = beta.IsEnabled = true; }
        }
        check = ActionButton(T("CheckUpdate"), async () => await CheckAsync());
        if (checkNow) _ = CheckAsync();
        return Card(Stack(Label(T("Updates") + " · " + UpdateService.Current, Heading, true),
            autoCheck, Label(T("AutoCheckUpdatesHint"), Caption, false, Sub), beta, check, result));
    }
}
