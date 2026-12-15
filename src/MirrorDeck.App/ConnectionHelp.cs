using System.Runtime.InteropServices;
using Avalonia.Input.Platform;
using Avalonia.Threading;

namespace MirrorDeck.Desktop;

public sealed partial class Shell
{
    private string fixOriginPage = "Devices";
    private IReadOnlyList<ConnectionCheckItem> lastConnectionChecks = [];

    private void FixConnection(bool android)
    {
        fixOriginPage = android ? (vr ? "VR" : "Android") : "Devices";
        Go("FixConnection");
    }

    private Control FixConnectionPanel()
    {
        var summary = Label(T("Checking"), Body, true, Purple);
        var checksList = Stack();
        checksList.Spacing = SectionGap;
        Button? copyBtn = null;
        Button? rerunBtn = null;

        async Task RunChecks()
        {
            int currentGen = generation;
            summary.Text = T("Checking");
            summary.Foreground = Purple;
            checksList.Children.Clear();
            if (rerunBtn != null) rerunBtn.IsEnabled = false;
            if (copyBtn != null) copyBtn.IsEnabled = false;

            try
            {
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(lifetime.Token);
                timeout.CancelAfter(TimeSpan.FromSeconds(8));
                var input = await ProbeConnectionAsync(timeout.Token).WaitAsync(timeout.Token);
                if (page != "FixConnection" || currentGen != generation || lifetime.IsCancellationRequested) return;

                var items = ConnectionDiagnostics.Evaluate(input);
                lastConnectionChecks = items;

                int fails = items.Count(i => i.Status == CheckStatus.Fail);
                int warns = items.Count(i => i.Status == CheckStatus.Warn);
                summary.Text = fails > 0 ? T("FixSummaryIssues", fails, warns)
                    : warns > 0 ? T("FixSummaryWarnings", warns)
                    : T("FixSummaryReady");
                summary.Foreground = fails > 0 ? DangerBrush : warns > 0 ? WarningBrush : Green;

                foreach (var item in items)
                    checksList.Children.Add(RenderCheckCard(item, () => _ = RunChecks()));

                if (copyBtn != null) copyBtn.IsEnabled = true;
            }
            catch (OperationCanceledException)
            {
                if (page != "FixConnection" || currentGen != generation) return;
                summary.Text = T("ScanTimeout");
                summary.Foreground = WarningBrush;
            }
            catch
            {
                if (page != "FixConnection" || currentGen != generation) return;
                summary.Text = T("Failed");
                summary.Foreground = DangerBrush;
            }
            finally
            {
                if (rerunBtn != null && page == "FixConnection" && currentGen == generation)
                    rerunBtn.IsEnabled = true;
            }
        }

        rerunBtn = ActionButton(T("RerunChecks"), () => _ = RunChecks(), true);
        copyBtn = ActionButton(T("CopyReport"), async () =>
        {
            try
            {
                string report = ConnectionDiagnostics.BuildRedactedReport(
                    lastConnectionChecks,
                    Settings,
                    UpdateService.Current,
                    RuntimeInformation.OSDescription,
                    RuntimeInformation.OSArchitecture.ToString());
                if (TopLevel.GetTopLevel(this)?.Clipboard is { } clipboard)
                {
                    await clipboard.SetTextAsync(report);
                    copyBtn!.Content = T("CopiedReport");
                }
                else Notify("Failed");
            }
            catch { Notify("Failed"); }
        });
        copyBtn.IsEnabled = false;

        var backBtn = ActionButton(T("Back"), () => Go(fixOriginPage));
        var header = Stack(
            Label(T("FixSubtitle"), Body, false, Sub),
            Row(rerunBtn, copyBtn, backBtn),
            summary);
        header.Spacing = SectionGap;

        Dispatcher.UIThread.Post(() => _ = RunChecks());
        return Stack(Card(header), checksList);
    }

    private Control RenderCheckCard(ConnectionCheckItem item, Action rerun)
    {
        (string glyph, IBrush ink) = item.Status switch
        {
            CheckStatus.Pass => ("✓", Green),
            CheckStatus.Warn => ("⚠", WarningBrush),
            CheckStatus.Fail => ("✕", DangerBrush),
            _ => ("ℹ", Purple)
        };

        var title = Row(Label(glyph, Heading, true, ink), Label(item.Title, Body, true));
        var detail = Label(item.Detail, Body, false, Sub);
        var body = Stack(title, detail);

        var buttons = Row();
        if (!string.IsNullOrEmpty(item.FixLabel) && item.FixAction != ConnectionFixAction.None)
            buttons.Children.Add(ActionButton(item.FixLabel, () => ExecuteFix(item.FixAction, item.ConfirmDetail, rerun), item.Status == CheckStatus.Fail));
        if (!string.IsNullOrEmpty(item.UndoLabel) && item.UndoAction != ConnectionFixAction.None)
            buttons.Children.Add(ActionButton(item.UndoLabel, () => ExecuteFix(item.UndoAction, item.UndoConfirmDetail, rerun)));
        if (buttons.Children.Count > 0) body.Children.Add(buttons);

        return Card(body);
    }

    private void ExecuteFix(ConnectionFixAction action, string? confirmDetail, Action rerun)
    {
        async Task RunAction()
        {
            string exePath = File.Exists(Path.Combine(AppContext.BaseDirectory, "MirrorDeck.App.exe"))
                ? Path.Combine(AppContext.BaseDirectory, "MirrorDeck.App.exe")
                : Environment.ProcessPath ?? string.Empty;

            switch (action)
            {
                case ConnectionFixAction.AddFirewallRules:
                    if (!await Task.Run(() => NetworkDiagnostics.TryAddPrivateFirewallRules(exePath))) Notify("Failed");
                    rerun();
                    break;
                case ConnectionFixAction.RemoveFirewallRules:
                    if (!await Task.Run(() => NetworkDiagnostics.TryRemovePrivateFirewallRules(exePath))) Notify("Failed");
                    rerun();
                    break;
                case ConnectionFixAction.SwitchNetworkToPrivate:
                    if (!await Task.Run(NetworkDiagnostics.TrySetPrivateNetworkProfile)) Notify("Failed");
                    rerun();
                    break;
                case ConnectionFixAction.OpenNetworkSettings:
                    if (!NetworkDiagnostics.TrySwitchActiveNetworksToPrivate()) Notify("Failed");
                    break;
                case ConnectionFixAction.OpenProjectingSettings:
                    Link("ms-settings:project");
                    break;
                case ConnectionFixAction.OpenToolSetup:
                    Go("Settings");
                    break;
                case ConnectionFixAction.RetryAirPlay:
                    Go("Devices");
                    _ = Receive(ReceiverAction.AirPlay);
                    break;
                case ConnectionFixAction.RestartAdb:
                    var installed = locator.Find(Settings);
                    if (installed == null) { Go("Settings"); return; }
                    await new Discovery(installed, runner, () => Platform.PrivateNetwork).Restart(lifetime.Token);
                    rerun();
                    break;
            }
        }

        if (!string.IsNullOrWhiteSpace(confirmDetail))
        {
            Details(T("Confirm"), Stack(
                Label(confirmDetail),
                Row(
                    ActionButton(T("Confirm"), () => { CloseDetails(); _ = RunAction(); }, true),
                    ActionButton(T("Back"), CloseDetails))));
            return;
        }
        _ = RunAction();
    }

    private async Task<ConnectionProbeInput> ProbeConnectionAsync(CancellationToken token)
    {
        if (model.Testing)
        {
            return new ConnectionProbeInput(
                Platform.CustomTitleBar, true, false, false, true, true, [], "127.0.0.1",
                AppleOn, [], [], false, 0, 0, 0, 0, false, null);
        }

        bool isWindows = Platform.CustomTitleBar && OperatingSystem.IsWindows();
        NetworkSnapshot? net = null;
        bool dnsClient = false;
        bool? firewallRules = null;
        IReadOnlyList<int> busyTcp = [], busyUdp = [];

        if (isWindows)
        {
            await Task.Run(() =>
            {
                net = NetworkDiagnostics.Inspect(smart == true, false);
                dnsClient = NetworkDiagnostics.IsWindowsDnsClientRunning();
                string exePath = Path.Combine(AppContext.BaseDirectory, "MirrorDeck.App.exe");
                if (!File.Exists(exePath)) exePath = Environment.ProcessPath ?? string.Empty;
                firewallRules = NetworkDiagnostics.HasPrivateFirewallRules(exePath);
                if (!AppleOn)
                {
                    (busyTcp, busyUdp) = NetworkDiagnostics.FindBusyPorts(
                        [Settings.AirPlayMirrorPort, Settings.AirPlayRaopPort],
                        [6000, 6001, 7011]);
                }
            }, token).ConfigureAwait(false);
        }
        else
        {
            net = await Task.Run(() => NetworkDiagnostics.Inspect(false, false), token).ConfigureAwait(false);
        }

        var installed = locator.Find(Settings);
        bool adbInstalled = installed != null;
        int auth = 0, unauth = 0, offline = 0, wireless = 0;
        bool adbTimedOut = false;
        string? adbError = null;

        if (installed != null)
        {
            try
            {
                using var adbCts = CancellationTokenSource.CreateLinkedTokenSource(token);
                adbCts.CancelAfter(TimeSpan.FromSeconds(5));
                var targets = await new Discovery(installed, runner, () => Platform.PrivateNetwork).List(adbCts.Token).WaitAsync(adbCts.Token).ConfigureAwait(false);
                foreach (var t in targets)
                {
                    if (t.Authorized) auth++;
                    else if (t.State == "unauthorized") unauth++;
                    else if (t.State == "offline") offline++;
                    if (t.Wireless) wireless++;
                }
            }
            catch (OperationCanceledException) when (!token.IsCancellationRequested)
            {
                adbTimedOut = true;
            }
            catch (OperationCanceledException)
            {
                adbTimedOut = true;
            }
            catch (Exception ex)
            {
                adbError = ex.Message;
            }
        }

        var virtualAdapters = net?.Adapters.Where(a => a.IsVirtual).Select(a => a.Name).Distinct().ToArray() ?? [];
        string? advertisedIp = net?.Adapters.FirstOrDefault(a => !a.IsVirtual && a.IPv4 == Settings.PreferredLanIpv4)?.IPv4
            ?? net?.PrimaryLanIpv4;

        return new ConnectionProbeInput(
            isWindows,
            net?.HasActiveLan ?? false,
            net?.IsPublicNetworkProfile ?? false,
            net?.BonjourRunning ?? false,
            dnsClient,
            firewallRules,
            virtualAdapters,
            advertisedIp,
            AppleOn,
            busyTcp,
            busyUdp,
            adbInstalled,
            auth,
            unauth,
            offline,
            wireless,
            adbTimedOut,
            adbError);
    }
}
