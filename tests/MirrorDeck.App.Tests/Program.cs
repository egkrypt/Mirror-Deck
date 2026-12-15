using MirrorDeck.Core;
using MirrorDeck.Desktop;

if (args is ["--job-child"])
{
    await Task.Delay(TimeSpan.FromSeconds(20));
    return;
}
if (args is ["--job-parent"])
{
    using var child = MirrorDeck.Platform.Windows.ChildJob.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
    {
        UseShellExecute = false, CreateNoWindow = true, ArgumentList = { "--job-child" }
    });
    Console.WriteLine(child.Id);
    await Task.Delay(TimeSpan.FromSeconds(20));
    return;
}
if (OperatingSystem.IsWindows())
{
    using var parent = System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(Environment.ProcessPath!)
    {
        UseShellExecute = false, RedirectStandardOutput = true, CreateNoWindow = true, ArgumentList = { "--job-parent" }
    })!;
    string? id = await parent.StandardOutput.ReadLineAsync().WaitAsync(TimeSpan.FromSeconds(5));
    using var child = System.Diagnostics.Process.GetProcessById(int.Parse(id!));
    parent.Kill();
    await parent.WaitForExitAsync();
    await child.WaitForExitAsync().WaitAsync(TimeSpan.FromSeconds(4));
    Console.WriteLine("Windows job terminated a child on abrupt parent exit.");
}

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
    if (new ShellModel(host).Settings.DisplayName != "Before") throw new Exception();
    Console.WriteLine("Settings reload passed.");
}
finally { dir.Delete(true); }

sealed class FakeHost(string directory) : IPlatform
{
    public bool Available => true;
    public bool CanCapture => true;
    public bool CustomTitleBar => false;
    public bool PrivateNetwork => false;
    public string ConfigPath => directory;
    public string DataPath => directory;
    public IDeviceStore Devices() => throw new NotSupportedException();
}
