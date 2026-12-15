using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public sealed record AndroidTarget(string Serial, string Model, string State, bool Wireless)
{
    public string LocalId => "android-" + Convert.ToHexString(SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(Serial)));
    public ReceiverMode Mode => Wireless ? ReceiverMode.AndroidWifi : ReceiverMode.AndroidUsb;
    public bool Authorized => State == "device";
    public override string ToString() => $"{Model}  ·  {(Wireless ? "Wi-Fi" : "USB")}  ·  {(Authorized ? "Ready" : State)}";
}

public static class AdbDevices
{
    public static List<AndroidTarget> ParseDevices(string response)
    {
        var result = new List<AndroidTarget>();
        foreach (string line in response.Split('\n'))
        {
            var fields = line.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries);
            if (fields.Length < 2 || fields[1] is not ("device" or "unauthorized" or "offline")) continue;
            string id = fields[0];
            if (!Regex.IsMatch(id, @"\A[A-Za-z0-9][A-Za-z0-9._:-]{0,180}\z") || id.StartsWith("emulator-")) continue;
            bool wireless = id.Contains(':') || id.Contains("._adb-tls-");
            var model = fields.FirstOrDefault(f => f.StartsWith("model:"))?[6..].Replace('_',' ') ?? "Android device";
            result.Add(new AndroidTarget(id, model, fields[1], wireless));
        }
        return result;
    }
}
