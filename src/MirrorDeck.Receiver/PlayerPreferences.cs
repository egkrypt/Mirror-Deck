using System.IO;
using System.Text.Json;

namespace MirrorDeck.App;

internal sealed class PlayerPreferences
{
    public bool Pinned { get; set; }
    public bool FloatingHeader { get; set; }
    public bool HeaderHidden { get; set; }
    public double X { get; set; } = .5;
    public double Y { get; set; }

    public static PlayerPreferences Load(string path)
    {
        try { return JsonSerializer.Deserialize<PlayerPreferences>(File.ReadAllText(path)) ?? new(); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or JsonException) { return new(); }
    }
    public void Save(string path)
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            File.WriteAllText(path, JsonSerializer.Serialize(this));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
    }
}
