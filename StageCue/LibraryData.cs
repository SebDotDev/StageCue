using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
namespace StageCue;

// Only this descriptive subset crosses the boundary into the show.
public sealed record Credit(string Provider, long Id, string Creator, string SourcePage, string Profile);
internal sealed record FormatChoice(string Url, int Width, int Height, string Thumbnail = "")
{
    public int Short => Math.Min(Width, Height);
    public int Long => Math.Max(Width, Height);
}
internal sealed record ResultClip(Credit By, string Title, int Duration, string Poster, FormatChoice File, FormatChoice Small, DateTime Saved)
{
    public bool Installed { get; init; }
    public string? Song { get; init; }
    public string Tags { get; init; } = "";
    public string Key => (Installed ? "Loop-" : "") + By.Provider + "-" + By.Id;
    public bool Demo => !Installed && By.Provider == "StageCue";
    public bool Offline => Demo || Installed;
    public string Resolution => $"{File.Width} × {File.Height}";
}
internal sealed record InstalledLoop(Credit By, string Title, int Duration, int Width, int Height, string Tags, string? Song = null);
internal sealed record LibraryQuery(int Source, string Keyword, int Orientation, int Resolution, int Length)
{
    public string? Song { get; init; }
    public bool Accept(ResultClip x)
    {
        int w = x.File.Width, h = x.File.Height;
        return (Orientation switch { 1 => w > h, 2 => h > w, 3 => w == h, _ => true })
          && x.File.Short >= (Resolution switch { 1 => 720, 2 => 1080, _ => 0 })
          && (Length switch { 1 => x.Duration <= 10, 2 => x.Duration > 10 && x.Duration <= 30, 3 => x.Duration > 30, _ => true });
    }
}
internal sealed record LibraryPage(List<ResultClip> Items, bool More, string Status);
internal sealed class LibraryProblem(string message) : Exception(message);
internal sealed class LibraryStore(string root)
{
    public readonly string Root = root;
    static readonly byte[] entropy = Encoding.UTF8.GetBytes("StageCue/Library/v1");
    string PathFor(string id) => Path.Combine(Root, id + ".bin");
    static string KeyId(string provider) => provider switch { "Pixabay" => "pixabay", "Pexels" => "pexels", _ => throw new ArgumentException() };
    void Put(string id, byte[] bytes)
    {
        Directory.CreateDirectory(Root);
        string temp = Path.Combine(Root, Guid.NewGuid() + ".tmp");
        try
        {
            File.WriteAllBytes(temp, ProtectedData.Protect(bytes, entropy, DataProtectionScope.CurrentUser));
            File.Move(temp, PathFor(id), true);
        }
        finally { File.Delete(temp); }
    }
    byte[]? Get(string id)
    {
        var path = PathFor(id);
        if (!File.Exists(path)) return null;
        return ProtectedData.Unprotect(File.ReadAllBytes(path), entropy, DataProtectionScope.CurrentUser);
    }
    public void SaveKey(string provider, string key)
    {
        key = key.Trim();
        if (key.Length == 0 || key.Length > 512 || key.Any(c => c <= 32 || c > 126)) throw new LibraryProblem("Paste a single API key without spaces.");
        var bytes = Encoding.UTF8.GetBytes(key);
        try { Put(KeyId(provider), bytes); } finally { CryptographicOperations.ZeroMemory(bytes); }
    }
    public void RemoveKey(string provider) => File.Delete(PathFor(KeyId(provider)));
    public string? Key(string provider)
    {
        try
        {
            var bytes = Get(KeyId(provider));
            if (bytes == null) return null;
            try { return Encoding.UTF8.GetString(bytes); } finally { CryptographicOperations.ZeroMemory(bytes); }
        }
        catch { throw new LibraryProblem("Cannot read saved key. Replace it in API keys."); }
    }
    public bool Has(string provider) => File.Exists(PathFor(KeyId(provider)));
    public List<ResultClip> Favorites()
    {
        var data = Get("favorites");
        return data == null ? [] : JsonSerializer.Deserialize<List<ResultClip>>(data) ?? [];
    }
    public void Toggle(ResultClip x)
    {
        var list = Favorites();
        if (list.RemoveAll(a => a.Key == x.Key) == 0) list.Insert(0, x);
        Put("favorites", JsonSerializer.SerializeToUtf8Bytes(list));
    }
    static string CacheId(string route) => "page-" + Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(route)));
    public LibraryPage? Cached(string route)
    {
        string id = CacheId(route);
        try
        {
            if ((DateTime.UtcNow - File.GetLastWriteTimeUtc(PathFor(id))).TotalHours >= 24) return null;
            var data = Get(id); return data == null ? null : JsonSerializer.Deserialize<LibraryPage>(data);
        }
        catch { return null; }
    }
    public void Cache(string route, LibraryPage page)
    {
        Put(CacheId(route), JsonSerializer.SerializeToUtf8Bytes(page));
        foreach (string file in Directory.EnumerateFiles(Root, "page-*.bin").Take(200))
        {
            try { if (File.GetLastWriteTimeUtc(file) < DateTime.UtcNow.AddHours(-24)) File.Delete(file); } catch { }
        }
    }
}
