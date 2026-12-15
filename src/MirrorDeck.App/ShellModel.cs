using MirrorDeck.Core;

namespace MirrorDeck.Desktop;

public sealed class ShellModel(IPlatform platform, string? testPath = null)
{
    private readonly ISettingsStore store = new SettingsStore(testPath ?? platform.ConfigPath);
    public IPlatform Platform => platform;
    public bool Testing => testPath != null;
    public IReadOnlyList<TrustedDevice> Saved => Testing ? [] : platform.Devices().GetAll();
    public SessionHistory History { get; } = new(testPath ?? platform.DataPath);
    public AppSettings Settings { get; private set; } = new SettingsStore(testPath ?? platform.ConfigPath).Load();
    public bool InReceiver { get; private set; }
    public void Save()
    {
        if (InReceiver) throw new InvalidOperationException();
        store.Save(Settings);
    }

    public async Task Receive(ReceiverAction action)
    {
        if (InReceiver || !platform.Available) throw new InvalidOperationException();
        InReceiver = true;
        try { await platform.OpenAsync(action); }
        finally { Settings = store.Load(); InReceiver = false; }
    }
}
