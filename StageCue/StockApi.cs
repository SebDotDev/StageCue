using System.Net;
using System.Windows.Media.Imaging;
using System.Net.Http;
using System.Text.Json;
namespace StageCue;

internal sealed class StockApi : IDisposable
{
    public const string Bay = "Pixabay", Pex = "Pexels";
    public const string BaySite = "https://pixabay.com/api/docs/", PexSite = "https://www.pexels.com/api/";
    const string bayApi = "https://pixabay.com/api/videos/", pexApi = "https://api.pexels.com/v1/videos/";
    public readonly LibraryStore Store;
    readonly HttpClient http;
    readonly SemaphoreSlim posters = new(3);
    readonly string loops;
    IEnumerable<string> Catalogs => new[] { "concert.json", "index.json", "originals.json" }.Select(name => Path.Combine(loops, name)).Where(File.Exists);
    public bool HasLoops => Catalogs.Any();
    public StockApi(LibraryStore store, HttpMessageHandler? handler = null, string? loopFolder = null)
    {
        Store = store;
        loops = loopFolder ?? Path.Combine(AppContext.BaseDirectory, "Loops");
        http = new HttpClient(handler ?? new HttpClientHandler { AllowAutoRedirect = false, UseCookies = false, AutomaticDecompression = DecompressionMethods.All }) { Timeout = Timeout.InfiniteTimeSpan };
        http.DefaultRequestHeaders.UserAgent.ParseAdd("StageCue/0.4");
    }
    public static bool SafeHost(string url, params string[] suffixes)
    {
        return Uri.TryCreate(url, UriKind.Absolute, out var u) && u.Scheme == "https" && u.IsDefaultPort && u.UserInfo == "" &&
            suffixes.Any(d => u.IdnHost == d || u.IdnHost.EndsWith("." + d, StringComparison.OrdinalIgnoreCase));
    }
    static bool Media(string url) => SafeHost(url, "pixabay.com", "pexels.com", "vimeo.com", "vimeocdn.com", "pexels.io");
    static string PublicLink(string url, string domain) => SafeHost(url, domain) ? new Uri(url).GetLeftPart(UriPartial.Path) : "";
    public static string WebSearch(string text) => "https://www.pexels.com/search/videos/" + Uri.EscapeDataString(text.Trim()) + "/";
    static string StringAt(JsonElement o, string name) => o.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.String ? x.GetString() ?? "" : "";
    static int Number(JsonElement o, string name) => o.TryGetProperty(name, out var x) && x.ValueKind == JsonValueKind.Number && x.TryGetInt32(out var y) ? y : 0;
    static ResultClip? ParseItem(JsonElement hit, string provider)
    {
        bool bay = provider == Bay;
        var files = new List<FormatChoice>();
        int id = Number(hit, "id");
        if (id <= 0) return null;
        var page = PublicLink(StringAt(hit, bay ? "pageURL" : "url"), bay ? "pixabay.com" : "pexels.com");
        if (page == "") return null;
        string author, profile, thumb = "", name;
        if (bay)
        {
            author = StringAt(hit, "user"); var uid = Number(hit, "user_id");
            profile = uid > 0 ? $"https://pixabay.com/users/{Uri.EscapeDataString(author.ToLowerInvariant())}-{uid}/" : page;
            name = StringAt(hit, "tags").Split(',')[0].Trim();
            foreach (var f in hit.GetProperty("videos").EnumerateObject())
            {
                var item = f.Value;
                var url = StringAt(item, "url");
                if (Media(url) && new Uri(url).AbsolutePath.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                    files.Add(new(url, Number(item, "width"), Number(item, "height"), StringAt(item, "thumbnail")));
            }
            thumb = files.OrderBy(x => x.Long).Select(x => x.Thumbnail).FirstOrDefault(Media) ?? "";
        }
        else
        {
            var user = hit.GetProperty("user");
            author = StringAt(user, "name"); profile = PublicLink(StringAt(user, "url"), "pexels.com");
            thumb = StringAt(hit, "image");
            name = Uri.UnescapeDataString(new Uri(page).Segments.Last().Trim('/')).Replace(id.ToString(), "").Replace('-', ' ').Trim();
            foreach (var item in hit.GetProperty("video_files").EnumerateArray())
            {
                var url = StringAt(item, "link");
                if (StringAt(item, "file_type") == "video/mp4" && Media(url)) files.Add(new(url, Number(item, "width"), Number(item, "height")));
            }
        }
        if (!Media(thumb)) thumb = "";
        var options = files.Where(f => f.Short > 0 && f.Long <= 1920 && f.Short <= 1080).OrderBy(x => x.Long).ThenBy(x => x.Short).ToList();
        if (options.Count == 0) return null;
        if (author.Length == 0) author = provider + " contributor";
        if (name.Length == 0) name = provider + " " + id;
        if (name.Length > 70) name = name[..70];
        var credit = new Credit(provider, id, author, page, profile == "" ? page : profile);
        return new(credit, name, Number(hit, "duration"), thumb, options.Last(), options.LastOrDefault(x => x.Long <= 720) ?? options.First(), DateTime.UtcNow);
    }
    static LibraryPage Parse(byte[] bytes, string provider, int page, bool detail)
    {
        using var doc = JsonDocument.Parse(bytes);
        var root = doc.RootElement;
        bool bay = provider == Bay;
        List<ResultClip> items = [];
        void Add(JsonElement e)
        {
            try { var clip = ParseItem(e, provider); if (clip != null) items.Add(clip); }
            catch (Exception ex) when (ex is KeyNotFoundException or InvalidOperationException or UriFormatException) { }
        }
        if (detail && !bay) Add(root);
        else foreach (var hit in root.GetProperty(bay ? "hits" : "videos").EnumerateArray()) Add(hit);
        bool more = !detail && (Number(root, bay ? "totalHits" : "total_results") > page * 5 || !bay && StringAt(root, "next_page") != "");
        return new(items, more, items.Count == 0 ? "No usable MP4 on this page" : $"{items.Count} results");
    }
    static void Require(HttpResponseMessage response)
    {
        if (response.IsSuccessStatusCode) return;
        throw new LibraryProblem((int)response.StatusCode switch
        {
            401 or 403 => "Key rejected or access denied. Check API keys.",
            400 => "Check API key and search terms.",
            429 => "Rate limit reached. Wait before searching again.",
            404 => "Video or service not found. Try another search.",
            _ => "Service unavailable. Try later."
        });
    }
    async Task<LibraryPage> Page(string provider, string term, int page, CancellationToken token, long? id = null)
    {
        try
        {
            bool bay = provider == Bay;
            var key = Store.Key(provider);
            if (key == null) throw new LibraryProblem(bay ? "Add a key in API keys." : "Existing key required. Use web search.");
            string query = Uri.EscapeDataString(term);
            var route = bay ? bayApi + "?" + (id != null ? $"id={id}" : $"q={query}&safesearch=true&per_page=5&page={page}") :
                pexApi + (id != null ? $"videos/{id}" : $"search?query={query}&per_page=5&page={page}");
            if (Store.Cached(route) is { } cached) return cached with { Status = cached.Status + " · cached" };
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(token);
            linked.CancelAfter(TimeSpan.FromSeconds(18));
            using var request = new HttpRequestMessage(HttpMethod.Get, bay ? route + "&key=" + Uri.EscapeDataString(key) : route);
            if (!bay && !request.Headers.TryAddWithoutValidation("Authorization", key)) throw new LibraryProblem("Check the saved Pexels key.");
            using var response = await http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token).ConfigureAwait(false);
            Require(response);
            var bytes = await Bytes(response, 3 * 1024 * 1024, linked.Token).ConfigureAwait(false);
            var result = Parse(bytes, provider, page, id != null);
            // Serialize only parsed metadata. Never persist request URLs, headers, or response bodies.
            Store.Cache(route, result);
            return result;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested) { throw; }
        catch (LibraryProblem ex) { return new([], false, ex.Message); }
        catch (HttpRequestException) { return new([], false, "Offline or service unreachable. Check connection."); }
        catch (OperationCanceledException) { return new([], false, "Search timed out. Retry."); }
        catch (IOException) { return new([], false, "Check connection and local cache space."); }
        catch { return new([], false, "Could not read results. Check setup and retry."); }
    }
    internal static List<ResultClip> Local()
    {
        return Show.Load(Program.Demo).Cues.Select((c, i) =>
        {
            var file = new FormatChoice("", 960, 540);
            return new ResultClip(new Credit("StageCue", i + 1, "StageCue originals", "", ""), c.Name, 6, "", file, file, DateTime.UnixEpoch);
        }).ToList();
    }
    internal string LoopFile(Credit by)
    {
        // Resolve only provider IDs, never a path supplied by a catalog or a favorite.
        if (by.Provider is not (Pex or Bay or "StageCue") || by.Id <= 0) throw new LibraryProblem("Invalid offline loop ID.");
        return Path.Combine(loops, $"{by.Provider}-{by.Id}.mp4");
    }
    internal List<ResultClip> InstalledLoops(string? song = null)
    {
        var list = new List<ResultClip>();
        foreach (string catalog in Catalogs)
        {
            var entries = JsonSerializer.Deserialize<InstalledLoop[]>(File.ReadAllText(catalog));
            foreach (var entry in entries ?? [])
            {
                if (entry?.By is not { Provider: Pex or Bay or "StageCue", Id: > 0 } by || string.IsNullOrWhiteSpace(entry.Title) ||
                    entry.Width <= 0 || entry.Height <= 0 || entry.Duration <= 0 || (song != null && entry.Song != song)) continue;
                if (!File.Exists(LoopFile(by)))
                {
                    if (song != null) throw new LibraryProblem("Missing loop • " + entry.Title);
                    continue;
                }
                var media = new FormatChoice("", entry.Width, entry.Height);
                list.Add(new(by, entry.Title, entry.Duration, "", media, media, DateTime.UnixEpoch)
                    { Installed = true, Tags = entry.Tags, Song = entry.Song });
            }
        }
        return list.DistinctBy(x => x.Key).ToList();
    }
    string OfflineFile(ResultClip item)
    {
        if (item.Installed) return LoopFile(item.By);
        var data = Show.Load(Program.Demo);
        return data.PathOf(data.Cues.ElementAt(checked((int)item.By.Id - 1)).File);
    }
    public async Task<LibraryPage> Search(LibraryQuery q, int page, CancellationToken token)
    {
        if (q.Source >= 3)
        {
            var (items, note) = q.Source switch
            {
                3 => (Local(), "Offline demo • Original loops only. No stock services contacted."),
                5 => (InstalledLoops(), "Installed loops • Click to preview or drag a loop to a song."),
                >= 6 when q.Song != null => (InstalledLoops(q.Song), q.Song + " • Preview a loop or add the full song to your setlist."),
                _ => (Store.Favorites(), "Favorites on this PC • Online items may need a connection.")
            };
            var list = items.Where(q.Accept).Where(x => string.IsNullOrWhiteSpace(q.Keyword) ||
                System.Globalization.CultureInfo.InvariantCulture.CompareInfo.IndexOf(
                    $"{x.Title} {x.Song} {x.Tags} {x.By.Creator} {x.By.Provider}", q.Keyword,
                    System.Globalization.CompareOptions.IgnoreCase | System.Globalization.CompareOptions.IgnoreNonSpace) >= 0).ToList();
            return new(list.Skip((page - 1) * 5).Take(5).ToList(), list.Count > page * 5, note);
        }
        if (string.IsNullOrWhiteSpace(q.Keyword)) return new([], false, "Enter a keyword to search for videos.");
        string[] sources = q.Source == 0 ? [Bay, Pex] : q.Source == 1 ? [Bay] : [Pex];
        var pages = await Task.WhenAll(sources.Select(source => Page(source, q.Keyword.Trim(), page, token))).ConfigureAwait(false);
        var merged = new List<ResultClip>();
        for (int i = 0; i < pages.Max(p => p.Items.Count); i++) foreach (var p in pages) if (i < p.Items.Count && q.Accept(p.Items[i])) merged.Add(p.Items[i]);
        string status = string.Join("     /     ", pages.Select((p, i) => sources[i] + " • " + p.Status));
        return new(merged, pages.Any(p => p.More), status);
    }
    async Task<HttpResponseMessage> Asset(string url, CancellationToken token)
    {
        for (int i = 0; i < 5 && Media(url); i++)
        {
            var response = await http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, token).ConfigureAwait(false);
            if (response.IsSuccessStatusCode) return response;
            using (response)
            {
                if ((int)response.StatusCode is >= 300 and < 400 && response.Headers.Location is { } next)
                {
                    url = new Uri(new Uri(url), next).AbsoluteUri; continue;
                }
                if ((int)response.StatusCode == 429) Require(response);
                throw new LibraryProblem("Media link unavailable. Refresh your search or choose another result.");
            }
        }
        throw new LibraryProblem("Unsupported media host or redirect.");
    }
    static async Task<byte[]> Bytes(HttpResponseMessage response, int max, CancellationToken token)
    {
        using var output = new MemoryStream();
        await Copy(response, output, max, null, token).ConfigureAwait(false);
        return output.ToArray();
    }
    static async Task Copy(HttpResponseMessage response, Stream output, long max, IProgress<long>? progress, CancellationToken token)
    {
        var length = response.Content.Headers.ContentLength;
        if (length > max) throw new LibraryProblem("File too large. Choose a shorter clip.");
        using var stream = await response.Content.ReadAsStreamAsync(token).ConfigureAwait(false);
        var buffer = new byte[81920]; long size = 0, last = 0;
        while (true)
        {
            var n = await stream.ReadAsync(buffer, token).ConfigureAwait(false);
            if (n == 0) break;
            size += n;
            if (size > max) throw new LibraryProblem("File too large. Choose a shorter clip.");
            await output.WriteAsync(buffer.AsMemory(0, n), token).ConfigureAwait(false);
            if (size - last > 512000) { progress?.Report(size); last = size; }
        }
        if (size == 0 || length != null && size != length) throw new LibraryProblem("Incomplete download. Please retry.");
    }
    public async Task<BitmapSource?> Poster(ResultClip x, CancellationToken token)
    {
        await posters.WaitAsync(token).ConfigureAwait(false);
        try
        {
            if (x.Offline) return await Task.Run(() => Thumbnails.Decode(OfflineFile(x)), token).ConfigureAwait(false);
            if (x.Poster == "") return null;
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
            timeout.CancelAfter(12000);
            using var response = await Asset(x.Poster, timeout.Token).ConfigureAwait(false);
            var data = await Bytes(response, 8 * 1024 * 1024, timeout.Token).ConfigureAwait(false);
            return await Task.Run(() =>
            {
                using var stream = new MemoryStream(data);
                var bmp = new BitmapImage();
                bmp.BeginInit(); bmp.CacheOption = BitmapCacheOption.OnLoad; bmp.StreamSource = stream; bmp.DecodePixelWidth = 360; bmp.EndInit(); bmp.Freeze(); return bmp;
            }, token).ConfigureAwait(false);
        }
        finally { posters.Release(); }
    }
    public async Task Fetch(ResultClip item, string path, bool preview, IProgress<long>? progress, CancellationToken token)
    {
        if (!item.Offline && (DateTime.UtcNow - item.Saved).TotalHours >= 24)
        {
            var fresh = await Page(item.By.Provider, "", 1, token, item.By.Id).ConfigureAwait(false);
            item = fresh.Items.FirstOrDefault(x => x.Key == item.Key) ?? throw new LibraryProblem("Refresh favorite • " + fresh.Status);
        }
        using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token); timeout.CancelAfter(TimeSpan.FromMinutes(5));
        bool created = false;
        try
        {
            using (var sink = new FileStream(path, FileMode.CreateNew, FileAccess.Write, FileShare.None, 81920, true))
            {
                created = true;
                if (item.Offline)
                {
                    using var local = File.OpenRead(OfflineFile(item));
                    await local.CopyToAsync(sink, timeout.Token).ConfigureAwait(false);
                }
                else
                {
                    using var response = await Asset((preview ? item.Small : item.File).Url, timeout.Token).ConfigureAwait(false);
                    await Copy(response, sink, (preview ? 128L : 512L) * 1024 * 1024, progress, timeout.Token).ConfigureAwait(false);
                }
            }
            await Task.Run(() =>
            {
                try
                {
                    using var file = File.OpenRead(path);
                    Span<byte> header = stackalloc byte[12];
                    file.ReadExactly(header);
                    if (!header[4..8].SequenceEqual("ftyp"u8)) throw new InvalidDataException();
                    Thumbnails.Decode(path);
                }
                catch { throw new LibraryProblem("Windows could not decode this MP4. Choose another clip."); }
            }, timeout.Token).ConfigureAwait(false);
            token.ThrowIfCancellationRequested();
        }
        catch { if (created) File.Delete(path); throw; }
    }
    public void Dispose() => http.Dispose();
}
