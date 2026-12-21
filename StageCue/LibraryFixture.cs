using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Windows.Media.Imaging;
namespace StageCue;

// Private handler for off-desktop diagnostics. No requests leave the process.
// Provider payloads reference generated StageCue material, never stock assets.
internal sealed class LibraryFixture : HttpMessageHandler
{
    public readonly string A = Guid.NewGuid().ToString("N"), B = Guid.NewGuid().ToString("N");
    public int BayRequests, PexRequests, Movies, Stills;
    public bool Leak, WrongPath, Offline, Pause, Corrupt, Truncate;
    public HttpStatusCode BayCode = HttpStatusCode.OK, PexCode = HttpStatusCode.OK;
    public string LastTerm = "";
    readonly byte[] poster, video;
    public LibraryFixture()
    {
        var show = Show.Load(Program.Demo);
        var path = show.PathOf(show.Cues.ElementAt(3).File);
        var jpeg = new JpegBitmapEncoder();
        jpeg.Frames.Add(BitmapFrame.Create(Thumbnails.Decode(path)));
        using var stream = new MemoryStream(); jpeg.Save(stream);
        poster = stream.ToArray(); video = File.ReadAllBytes(path);
    }
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellation)
    {
        if (Offline) throw new HttpRequestException("Fixture offline");
        var url = request.RequestUri!;
        string address = url.AbsoluteUri;
        var auth = request.Headers.TryGetValues("Authorization", out var values) ? values.Single() : "";
        bool bay = url.Host == "pixabay.com" && url.AbsolutePath == "/api/videos/";
        bool pex = url.Host == "api.pexels.com" && url.AbsolutePath == "/v1/videos/search";
        if (bay || pex)
        {
            if (bay) BayRequests++; else PexRequests++;
            if (bay && (!url.Query.Contains("key=" + A) || auth != "") || pex && (auth != B || address.Contains(B))) Leak = true;
            bool second = url.Query.Contains("page=2");
            LastTerm = url.Query.Contains("blue%20%26%20gold") ? "encoded" : "other";
            var code = bay ? BayCode : PexCode;
            if (code != HttpStatusCode.OK) return new(code) { Content = new StringContent(A + B) };
            string payload;
            if (bay)
            {
                var item = new
                {
                    id = second ? 303 : 101,
                    user = "Fixture Artist",
                    user_id = 33,
                    duration = 6,
                    tags = "Local video, test",
                    pageURL = "https://pixabay.com/videos/fixture-101/",
                    videos = new
                    {
                        large = new { url = "https://cdn.pixabay.com/4k.mp4", width = 3840, height = 2160 },
                        medium = new { url = "https://cdn.pixabay.com/movie.mp4", width = 1920, height = 1080, thumbnail = "https://cdn.pixabay.com/still.jpg" },
                        tiny = new { url = "https://cdn.pixabay.com/small.mp4", width = 640, height = 360, thumbnail = "https://cdn.pixabay.com/still.jpg" }
                    }
                };
                payload = JsonSerializer.Serialize(new { totalHits = 6, hits = new[] { item } });
            }
            else
            {
                var item = new
                {
                    id = second ? 404 : 202,
                    duration = 20,
                    user = new { name = "Local Artist", url = "https://www.pexels.com/@fixture" },
                    url = "https://www.pexels.com/video/local-fixture-202/",
                    image = "https://images.pexels.com/fixture.jpg",
                    video_files = new[]{
                    new{file_type="video/mp4",width=720,height=1280,link="https://videos.pexels.com/movie.mp4"},
                    new{file_type="video/mp4",width=360,height=640,link="https://videos.pexels.com/small.mp4"},
                    new{file_type="video/webm",width=1080,height=1920,link="https://videos.pexels.com/skip.webm"}}
                };
                payload = JsonSerializer.Serialize(new { total_results = 6, videos = new[] { item } });
            }
            return new(HttpStatusCode.OK) { Content = new StringContent(payload) };
        }
        if (auth != "" || address.Contains(A) || address.Contains(B)) Leak = true;
        if (url.AbsolutePath.EndsWith(".jpg"))
        {
            Stills++; return new(HttpStatusCode.OK) { Content = new ByteArrayContent(poster) };
        }
        if (url.AbsolutePath is "/movie.mp4" or "/small.mp4")
        {
            Movies++;
            if (Pause) await Task.Delay(-1, cancellation);
            var content = new ByteArrayContent(Corrupt ? [1, 2, 3] : video);
            if (Truncate) content.Headers.ContentLength = video.Length + 1000;
            return new(HttpStatusCode.OK) { Content = content };
        }
        WrongPath = true;
        return new(HttpStatusCode.NotFound);
    }
}
