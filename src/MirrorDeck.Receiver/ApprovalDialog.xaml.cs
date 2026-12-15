using System.Windows;

namespace MirrorDeck.App;

public partial class ApprovalDialog : Window
{
    public bool Allowed { get; private set; }
    public bool Remember { get; private set; }
    public bool Blocked { get; private set; }

    public ApprovalDialog(string deviceName, string model, string modeLabel, string? pin = null, bool pinOnly = false)
    {
        InitializeComponent();
        var expiry = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(pinOnly ? 60 : 28) };
        expiry.Tick += (_, _) => Close();
        Closed += (_, _) => expiry.Stop();
        expiry.Start();

        if (pinOnly)
        {
            TitleText.Text = "AirPlay Pairing PIN";
            MessageText.Text = "Enter the 4-digit PIN below on your Apple device to finish connecting.";
            PinContainer.Visibility = Visibility.Visible;
            PinText.Text = FormatPin(pin ?? "0000");
            ActionButtons.Visibility = Visibility.Collapsed;
            DismissPinBtn.Visibility = Visibility.Visible;
        }
        else
        {
            TitleText.Text = $"{deviceName} wants to mirror";
            MessageText.Text = string.IsNullOrWhiteSpace(model)
                ? $"Incoming {modeLabel} screen mirroring request. Allow this device to display on your PC?"
                : $"Incoming {modeLabel} screen mirroring request from {deviceName} ({model}).";
            if (!string.IsNullOrWhiteSpace(pin))
            {
                PinContainer.Visibility = Visibility.Visible;
                PinText.Text = FormatPin(pin);
            }
        }
    }

    private static string FormatPin(string pin) => string.Join(" ", pin.ToCharArray());

    private void OnAllow(object sender, RoutedEventArgs e)
    {
        Allowed = true;
        Remember = false;
        DialogResult = true;
        Close();
    }

    private void OnAlwaysAllow(object sender, RoutedEventArgs e)
    {
        Allowed = true;
        Remember = true;
        DialogResult = true;
        Close();
    }

    private void OnDismissPin(object sender, RoutedEventArgs e) => Close();

    private void OnDeny(object sender, RoutedEventArgs e)
    {
        Allowed = false;
        Remember = false;
        Blocked = false;
        DialogResult = false;
        Close();
    }

    private void OnBlock(object sender, RoutedEventArgs e)
    {
        Allowed = false;
        Remember = false;
        Blocked = true;
        DialogResult = false;
        Close();
    }
}
