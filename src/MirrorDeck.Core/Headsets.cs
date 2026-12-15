using System.Text.Json;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public sealed record Headset(string Id, string DisplayName, string Vendor, string[] Aliases, string Transport,
    string SupportLevel, string? Left, string? Right, QualityPreset DefaultPreset, string[] Steps, string[] KnownIssues)
{
    public static IReadOnlyList<Headset> Profiles { get; } = Load();
    public override string ToString() => Vendor == "Meta" ? "Meta " + DisplayName : DisplayName;

    private static Headset[] Load()
    {
        var assembly = typeof(Headset).Assembly;
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web)
        {
            Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() }
        };
        return assembly.GetManifestResourceNames().Where(n => n.Contains(".Profiles.") && n.EndsWith(".json"))
            .Select(name =>
            {
                using var stream = assembly.GetManifestResourceStream(name)!;
                return JsonSerializer.Deserialize<Headset>(stream, options)!;
            })
            .OrderBy(p => p.Vendor != "Meta").ThenBy(p => p.Id == "generic").ThenBy(p => p.Id, StringComparer.Ordinal).ToArray();
    }

    public static Headset? Detect(string model)
    {
        static string Key(string s) => Regex.Replace(s, "[^A-Za-z0-9]", "").ToUpperInvariant();
        return Profiles.FirstOrDefault(p => p.Transport == "ADB" &&
            p.Aliases.Append(p.DisplayName).Append(p.ToString()).Any(n => Key(n) == Key(model)));
    }

    public static bool ValidCrop(string? value)
    {
        if (value == null || !Regex.IsMatch(value, @"\A[0-9]{1,5}(:[0-9]{1,5}){3}\z")) return false;
        var n = value.Split(':').Select(int.Parse).ToArray();
        return n[0] >= 16 && n[1] >= 16 && n[0] + n[2] <= 16384 && n[1] + n[3] <= 16384;
    }
}
