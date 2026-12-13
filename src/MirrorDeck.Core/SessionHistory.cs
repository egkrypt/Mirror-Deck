using System.Text.Json;

namespace MirrorDeck.Core;

// Store only time and method, never addresses, names, keys or previews.
public sealed record SessionEntry(DateTimeOffset Started, string Method);
public sealed class SessionHistory(string directory)
{
    private string FilePath => Path.Combine(directory, "history.json");
    public IReadOnlyList<SessionEntry> Read()
    {
        try
        {
            if (!File.Exists(FilePath)) return [];
            return JsonSerializer.Deserialize<List<SessionEntry>>(File.ReadAllText(FilePath))?
                .Where(e => e != null).Take(50).ToList() ?? [];
        }
        catch (Exception ex) when (ex is IOException or JsonException or UnauthorizedAccessException) { return []; }
    }

    public void Add(string method)
    {
        Directory.CreateDirectory(directory);
        var records = Read().Prepend(new SessionEntry(DateTimeOffset.UtcNow, method)).Take(50);
        File.WriteAllText(FilePath + ".tmp", JsonSerializer.Serialize(records));
        File.Move(FilePath + ".tmp", FilePath, true);
    }

    public void Clear()
    {
        File.Delete(FilePath);
        File.Delete(FilePath + ".tmp");
    }
}
