using MirrorDeck.Core;
using MirrorDeck.Desktop;

var dir = Directory.CreateTempSubdirectory("md-ui-test-");
try
{
    var phone = new AndroidTarget("testA", "Phone", "device", false);
    var other = phone with { Serial = "testB" };
    if (ShellModel.SelectTarget([other], false, phone.LocalId, null) != null ||
        ShellModel.SelectTarget([other], false, null, phone.Serial) != null ||
        ShellModel.SelectTarget([other, phone], false, phone.LocalId, null) != phone ||
        ShellModel.SelectTarget([other], true, null, null) != null)
        throw new Exception("Selection silently switched devices");
    Console.WriteLine("Target selection, reconnect and removal passed.");
    var host = new FakeHost(dir.FullName);
    var vm = new ShellModel(host);
    vm.Settings.DisplayName = "Before";
    vm.Save();
    var session = vm.Receive(ReceiverAction.AirPlay);
    if (!vm.InReceiver) throw new Exception();
    try { await vm.Receive(ReceiverAction.Hdmi); throw new Exception(); }
    catch (InvalidOperationException) {}
    new SettingsStore(dir.FullName).Save(new() { DisplayName = "After" });
    host.End.SetResult();
    await session;
    if (vm.InReceiver || vm.Settings.DisplayName != "After") throw new Exception();
    Console.WriteLine("Exclusive session and settings reload passed.");
}
finally { dir.Delete(true); }

sealed class FakeHost(string directory) : IPlatform
{
    public TaskCompletionSource End = new();
    public bool Available => true;
    public bool CanCapture => true;
    public bool CustomTitleBar => false;
    public bool PrivateNetwork => false;
    public string ConfigPath => directory;
    public string DataPath => directory;
    public IDeviceStore Devices() => throw new NotSupportedException();
    public Task<bool> SmartViewAsync() => Task.FromResult(false);
    public Task OpenAsync(ReceiverAction action) => End.Task;
}
