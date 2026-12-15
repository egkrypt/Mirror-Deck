using System.Text;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

internal static class CustomizationFiles
{
    // The JSON id also becomes a file name on Windows and Linux.
    public static bool ValidId(string? id) =>
        id is { Length: >= 1 and <= 48 } &&
        Regex.IsMatch(id, @"\A[a-z0-9][a-z0-9_-]*\z", RegexOptions.CultureInvariant) &&
        !Regex.IsMatch(id, @"\A(con|prn|aux|nul|com[1-9]|lpt[1-9])\z", RegexOptions.CultureInvariant);

    public static string Read(string file)
    {
        var info = new FileInfo(file);
        if ((info.Attributes & FileAttributes.ReparsePoint) != 0)
            throw new IOException("Choose a regular JSON file instead of a link.");
        using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.Read);
        if (stream.Length > CustomizeStore.MaxFileBytes)
            throw new IOException("File exceeds the 256 KiB size limit.");
        var bytes = new byte[(int)stream.Length];
        stream.ReadExactly(bytes);
        using var reader = new StreamReader(new MemoryStream(bytes), Encoding.UTF8, detectEncodingFromByteOrderMarks: true);
        return reader.ReadToEnd();
    }

    public static IReadOnlyList<string> Save(string directory, string id, string json)
    {
        if (!ValidId(id)) return ["Invalid customization id."];
        if (Encoding.UTF8.GetByteCount(json) > CustomizeStore.MaxFileBytes)
            return ["File exceeds the 256 KiB size limit."];
        try
        {
            Directory.CreateDirectory(directory);
            Write(Path.Combine(directory, id + ".json"), json);
            return [];
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            return ["Cannot save this customization. Check folder permissions and free space."];
        }
    }

    private static void Write(string path, string json)
    {
        var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
        try
        {
            using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None))
            using (var writer = new StreamWriter(stream))
                writer.Write(json);
            File.Move(temporary, path, overwrite: true);
        }
        finally { File.Delete(temporary); }
    }
}
