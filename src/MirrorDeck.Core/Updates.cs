using System.Net.Http.Json;
using System.Security.Cryptography;
using System.Text.Json.Serialization;
using System.Text.RegularExpressions;

namespace MirrorDeck.Core;

public record ReleaseFile(string Name, string State, long Size, string? Digest);
public record Release([property: JsonPropertyName("tag_name")] string Tag, bool Draft, bool Prerelease, ReleaseFile[] Assets);
public record Update(string Tag, ReleaseFile? Setup)
{
    public string Page => "https://github.com/egkrypt/Mirror-Deck/releases/tag/" + Tag;
}
public interface IUpdateService
{
    Task<Update?> Check(bool beta, CancellationToken token);
    Task<string> Download(Update release, string directory, CancellationToken token);
}

public sealed class UpdateService : IUpdateService
{
    private const string Repo = "https://github.com/egkrypt/Mirror-Deck/releases/download/";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromMinutes(3) };
    public const string Current = "1.1.0-beta.1";

    private static (int, int, int, int)? Key(string tag)
    {
        var match = Regex.Match(tag, @"\Av([0-9]{1,6})\.([0-9]{1,6})\.([0-9]{1,6})(?:-beta\.([0-9]{1,6}))?\z");
        if (!match.Success) return null;
        int N(int i) => int.Parse(match.Groups[i].Value);
        return (N(1), N(2), N(3), match.Groups[4].Success ? N(4) : int.MaxValue);
    }

    public static Update? Select(IEnumerable<Release> releases, bool beta)
    {
        var current = Key("v" + Current)!.Value;
        foreach (var release in releases.Where(r => !r.Draft && (beta || !r.Prerelease && !r.Tag.Contains('-')))
                     .OrderByDescending(r => Key(r.Tag)))
        {
            if (Key(release.Tag) is not { } version || version.CompareTo(current) <= 0) continue;
            var file = release.Assets.FirstOrDefault(a => a.Name == $"MirrorDeck-{release.Tag[1..]}-Setup.exe" &&
                a.State == "uploaded" && a.Size is > 0 and <= 536870912 && a.Digest != null &&
                Regex.IsMatch(a.Digest, @"\Asha256:[0-9a-fA-F]{64}\z"));
            return new Update(release.Tag, file);
        }
        return null;
    }

    public async Task<Update?> Check(bool beta, CancellationToken token)
    {
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(token);
        deadline.CancelAfter(TimeSpan.FromSeconds(15));
        using var request = new HttpRequestMessage(HttpMethod.Get, "https://api.github.com/repos/egkrypt/Mirror-Deck/releases?per_page=50");
        request.Headers.UserAgent.ParseAdd("MirrorDeck/" + Current);
        using var response = await Client.SendAsync(request, deadline.Token);
        response.EnsureSuccessStatusCode();
        return Select(await response.Content.ReadFromJsonAsync<Release[]>(deadline.Token) ?? [], beta);
    }

    public async Task<string> Download(Update release, string directory, CancellationToken token)
    {
        if (release.Setup is not { } asset ||
            Select([new(release.Tag, false, true, [asset])], true)?.Setup != asset) throw new InvalidDataException();
        var target = Directory.CreateDirectory(Path.Combine(directory, "updates", Guid.NewGuid().ToString("N"))).FullName;
        string part = Path.Combine(target, "download.part");
        string path = Path.Combine(target, asset.Name);
        try
        {
            using var source = await Client.GetStreamAsync(Repo + release.Tag + "/" + asset.Name, token);
            await using (var output = new FileStream(part, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
            {
                var bytes = new byte[81920];
                int size;
                while ((size = await source.ReadAsync(bytes, token)) > 0)
                {
                    if (output.Length + size > asset.Size) throw new InvalidDataException();
                    await output.WriteAsync(bytes.AsMemory(0, size), token);
                }
                output.Position = 0;
                if (output.Length != asset.Size || !CryptographicOperations.FixedTimeEquals(
                    await SHA256.HashDataAsync(output, token), Convert.FromHexString(asset.Digest![7..])))
                    throw new InvalidDataException();
            }
            File.Move(part, path);
            return path;
        }
        finally { File.Delete(part); }
    }
}
