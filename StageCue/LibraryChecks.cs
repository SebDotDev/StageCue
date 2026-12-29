using System.Net;
using System.Text;
namespace StageCue;

public partial class Desk
{
    async Task LibraryChecks(string log, Action<bool, string> check, Func<Func<bool>, Task> until)
    {
        string dir = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(log))!, "stock-" + Guid.NewGuid().ToString("N"));
        var storage = new LibraryStore(Path.Combine(dir, "private"));
        var handler = new LibraryFixture();
        var loops = Path.Combine(dir, "Loops");
        stock = new StockApi(storage, handler, loops);
        var demo = StageCue.Show.Load(Program.Demo);
        var query = new LibraryQuery(0, "blue & gold", 0, 0, 0);
        Task<LibraryPage> Search(string term, int n = 1) => stock.Search(query with { Keyword = term }, n, CancellationToken.None);
        bool secret(string text) => text.Contains(handler.A) || text.Contains(handler.B);
        try
        {
            await until(() => transport.Live != null && transport.Standby?.Ready == true);
            var first = transport.Live!;
            var second = transport.Standby;
            OpenStock.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            await until(() => library && posterViews.Count == 5 && posterViews.Values.All(x => x.Source != null));
            var setup = BuildKeySheet();
            setup.Measure(new Size(590, 640)); setup.Arrange(new Rect(0, 0, 590, 640));
            check(setup.Title.Contains("API keys"), "masked setup dialog constructs in offscreen console");
            setup.Close();
            check(Providers.SelectedIndex == 3 && handler.BayRequests + handler.PexRequests + handler.Movies + handler.Stills == 0, "no-key demo opens with original thumbnails and zero HTTP");
            ForwardPage(this, new()); await until(() => page == 2 && posterViews.Count == 5 && posterViews.Values.All(x => x.Source != null));
            check(!PageNext.IsEnabled && PageBack.IsEnabled, "demo navigation reaches final results");
            void Down(ResultClip x)
            {
                var card = resultViews[x.Key];
                var point = card.TranslatePoint(new Point(58, 50), Workspace);
                new TestPointer(point, Mouse.MouseDownEvent).Send(posterViews[x.Key]);
                if (heldResult != x) throw new Exception("Library tile did not receive test event.");
            }
            void Up(Point point) => new TestPointer(point, UIElement.PreviewMouseLeftButtonUpEvent).Send(Workspace);
            void Preview(ResultClip x) { Down(x); Up(resultStart); }
            void Drag(ResultClip x, Point point)
            {
                Down(x);
                Workspace.RaiseEvent(new TestMove(point) { RoutedEvent = Mouse.PreviewMouseMoveEvent });
            }
            var local = results!.Items[3]; Preview(local);
            await until(() => silent?.Ready == true && silent.Position > .25 && SilentSurface.Frames > 0);
            Trigger("Key Space"); Trigger("Key B");
            check(transport.Live == first && transport.Standby == second && !transport.Mixing && !transport.Black && audio.PlayingFile == null && !audio.Capturing && projector == null, "private moving video leaves live, next, sound and output untouched");
            await Task.Delay(220); Snapshot(Path.ChangeExtension(log, "library.png"));
            var grid = ClipZone.TranslatePoint(new Point(220, 55), Workspace);
            Drag(local, grid);
            check(resultDrag && resultSlot == 1 && Insertion.Visibility == Visibility.Visible, "result drag shows destination slot in existing song grid");
            await Task.Delay(100); Snapshot(Path.ChangeExtension(log, "library-drag.png"));
            CancelResult(); Up(grid);
            check(!importing && show.Cues.Count() == 10, "cancelled result drag cannot import or trigger");
            HideLibrary(this, new()); await previewCleanup;
            check(!library && silent == null && transport.Live == first && transport.Standby == second && Directory.GetFiles(Path.Combine(storage.Root, "Preview")).Length == 0, "exit releases preview and keeps both playback slots");
            var missing = await Search(query.Keyword);
            check(missing.Items.Count == 0 && missing.Status.Contains("key") && handler.BayRequests + handler.PexRequests == 0, "missing credentials do not send requests");
            storage.SaveKey(StockApi.Bay, handler.A);
            var single = await Search(query.Keyword);
            check(single.Items.Count == 1 && single.Items[0].By.Provider == StockApi.Bay && handler.PexRequests == 0, "Pixabay alone when Pexels has no saved key");
            storage.SaveKey(StockApi.Pex, handler.B);
            var reloaded = new LibraryStore(storage.Root);
            check(reloaded.Key(StockApi.Bay) == handler.A && reloaded.Key(StockApi.Pex) == handler.B &&
                !Directory.EnumerateFiles(storage.Root).Any(p => secret(Encoding.UTF8.GetString(File.ReadAllBytes(p)))), "Windows per-user protected keys reload without plaintext on disk");
            var both = await Search(query.Keyword);
            check(both.Items.Count == 2 && handler.BayRequests == 1 && handler.PexRequests == 1 && handler.LastTerm == "encoded", "official endpoint formats and encoding, both providers, repeated Pixabay request cached");
            var b = both.Items[0]; var p = both.Items[1];
            check(b.File.Width == 1920 && b.Small.Width == 640 && p.Small.Width == 360 && p.File.Width == 720 && p.By.Creator == "Local Artist" && b.By.Creator == "Fixture Artist", "creator credits, MP4 variant selection and smaller preview variants");
            check((await stock.Search(query with { Orientation = 2, Length = 2, Resolution = 1 }, 1, default)).Items.Single().By.Provider == StockApi.Pex &&
                (await stock.Search(query with { Resolution = 2, Length = 1 }, 1, default)).Items.Single().By.Provider == StockApi.Bay &&
                (await stock.Search(query with { Orientation = 3 }, 1, default)).Items.Count == 0, "orientation, duration, size and empty results");
            var more = await Search(query.Keyword, 2);
            check(both.More && !more.More && more.Items.Count == 2 && more.Items[0].By.Id == 303, "page 2 for both provider formats");
            foreach (var f in Directory.GetFiles(storage.Root, "page-*.bin")) File.SetLastWriteTimeUtc(f, DateTime.UtcNow.AddHours(-25));
            int before = handler.BayRequests;
            await Search(query.Keyword);
            check(handler.BayRequests == before + 1, "24-hour disk cache expires");
            handler.BayCode = HttpStatusCode.TooManyRequests;
            var limited = await Search("limit");
            check(limited.Items.Count == 1 && limited.Items[0].By.Provider == StockApi.Pex && limited.Status.Contains("Rate limit") && !secret(limited.Status), "429 rate-limit state preserves Pexels and suppresses error body");
            handler.PexCode = HttpStatusCode.Unauthorized; handler.BayCode = HttpStatusCode.OK;
            var denied = await Search("denied");
            check(denied.Items.Count == 1 && denied.Status.Contains("Key rejected") && !secret(denied.Status), "401 auth state preserves Pixabay and suppresses error body");
            handler.PexCode = HttpStatusCode.OK; handler.Offline = true;
            var offline = await Search("offline");
            check(offline.Items.Count == 0 && offline.Status.Contains("Offline") && (await Search(query.Keyword)).Items.Count == 2, "offline feedback and cached search without network");
            handler.Offline = false;
            storage.Toggle(b); check(reloaded.Favorites().Single().Key == b.Key, "favorites survive reopening local store");
            storage.Toggle(b); check(reloaded.Favorites().Count == 0, "unstar removes local favorite");
            check(StockApi.WebSearch(query.Keyword) == "https://www.pexels.com/search/videos/blue%20%26%20gold/" &&
               !StockApi.SafeHost("https://pexels.com.invalid/", "pexels.com"), "browser-only web fallback constructs an encoded video search and restricts link hosts");
            Load(StageCue.Show.Load(demo.CopyTo(Path.Combine(dir, "working"))), true);
            await until(() => transport.Live != null && transport.Standby?.Ready == true);
            first = transport.Live!; second = transport.Standby;
            OpenLibrary(this, new()); Term.Text = query.Keyword; await RunSearch();
            await until(() => posterViews.Count == 2 && posterViews.Values.All(x => x.Source != null));
            check(handler.Movies == 0 && handler.Stills == 2, "two API result thumbnails, no bulk video retrieval");
            b = results!.Items[0]; p = results.Items[1];
            foreach (var video in results.Items)
            {
                Preview(video); await until(() => silent?.Ready == true && silent.Position > .15 && chosen == video);
                check(transport.Live == first && transport.Standby == second && projector == null && audio.PlayingFile == null, video.By.Provider + " mock HTTP private preview decodes real video");
            }
            var song = show.Songs[0]; var other = show.Songs[1]; int count = show.Cues.Count();
            handler.Corrupt = true; await Acquire(p, song, 1); handler.Corrupt = false;
            check(show.Cues.Count() == count && Transfer.Text == "Transfer failed", "invalid MP4 rejected before insertion");
            handler.Truncate = true; await Acquire(b, song, 1); handler.Truncate = false;
            check(show.Cues.Count() == count && Transfer.Text == "Transfer failed", "incomplete transfer rejected");
            handler.Pause = true; var cancel = Acquire(p, song, 1); await until(() => importing);
            StopPrivate(this, new()); await cancel; handler.Pause = false;
            check(!importing && show.Cues.Count() == count && !Directory.EnumerateFiles(Path.Combine(show.Folder, "Media"), "*.partial.mp4").Any(), "cancel cleans staging files and adds no cue");
            var prior = song.Clips.Select(c => c.Id).ToArray();
            check(!CurrentImport(demo, demo.Manifest, song, prior) && !CurrentImport(show, show.Manifest, song, prior.Reverse().ToArray()), "changed show or reordered destination blocks transfer commit");
            string collision = show.PathOf("Media/Pixabay-101.mp4");
            File.WriteAllText(collision, "keep");
            grid = ClipZone.TranslatePoint(new Point(220, 55), Workspace);
            Drag(b, grid); Up(grid);
            await until(() => !importing && song.Clips.Count == 9 && transport.Standby?.Ready == true);
            check(song.Clips[1].Credit == b.By && song.Clips[1].File == "Media/Pixabay-101 (2).mp4" && File.ReadAllText(collision) == "keep" && transport.Live == first && transport.Standby?.Clip == song.Clips[1], "Pixabay direct grid insertion, collision safety and next preload");
            var row = Setlist.Children[1];
            var songPoint = row.TranslatePoint(new Point(43, 25), Workspace);
            Drag(p, songPoint); check(resultSong == other && resultSlot == 2, "song drop targets correct named destination");
            Up(songPoint); await until(() => !importing && other.Clips.Count == 3);
            check(other.Clips.Last().Credit == p.By && transport.Live == first && !transport.Waiting && !transport.Mixing, "Pexels drag onto another song appends without taking it live");
            AddResult.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); await until(() => !importing && other.Clips.Count == 4);
            check(other.Clips.Last().Credit == p.By && other.Clips[^1].File != other.Clips[^2].File, "click-to-add fallback uses visible target and unique filename");
            check(!handler.WrongPath && !handler.Leak, "no API key forwarded to media endpoints or wrong provider");
            SaveNow();
            string portable = show.CopyTo(Path.Combine(dir, "relocated"));
            var json = File.ReadAllText(portable);
            check(!secret(json) && !json.Contains("cdn.pixabay") && !json.Contains("videos.pexels") && !json.Contains("partial.mp4"), "export excludes keys, temporary paths and delivery links");
            HideLibrary(this, new()); await previewCleanup;
            storage.RemoveKey(StockApi.Bay); storage.RemoveKey(StockApi.Pex); handler.Offline = true;
            check(!storage.Has(StockApi.Bay) && !storage.Has(StockApi.Pex), "remove both saved keys");
            Load(StageCue.Show.Load(portable)); show.Seconds = 0;
            foreach (var credit in new[] { b.By, p.By })
            {
                var clip = show.Cues.First(c => c.Credit == credit);
                Cue(clip); await until(() => transport.Live?.Clip == clip && transport.Live.Position > .1);
                check(show.Missing().Length == 0 && clip.File.StartsWith("Media/"), credit.Provider + " relocated show plays offline without keys and retains attribution");
            }
            Directory.CreateDirectory(loops);
            var loop = new InstalledLoop(p.By, "Moonlight", 6, 960, 540, "forest trees");
            StageCue.Show.Write(Path.Combine(loops, "index.json"), new[] { loop, loop, loop with { By = p.By with { Id = 9999 } } });
            File.Copy(demo.PathOf(demo.Cues.First().File), Path.Combine(loops, p.Key + ".mp4"));
            OpenLibrary(this, new());
            await until(() => posterViews.Count == 1 && posterViews.Values.Single().Source != null);
            check(Providers.SelectedIndex == 5 && results!.Items.Single().Installed, "installed loops show available files once with offline posters");
            Term.Text = "TREES"; await RunSearch();
            var installed = results!.Items.Single();
            storage.Toggle(installed);
            var favorite = storage.Favorites().Single();
            check(favorite.Installed && favorite.Key != p.Key && favorite.By == p.By, "installed tag search and favorites preserve credits separately from online versions");
            await Acquire(favorite);
            await until(() => silent?.Ready == true && silent.Position > .15);
            var targetSong = show.Songs.First();
            await Acquire(favorite, targetSong, 0);
            var imported = targetSong.Clips[0];
            check(imported.Name == loop.Title && imported.Credit == p.By && imported.Loop && show.Missing().Length == 0,
                "installed loops preview and copy into songs with networking disabled");
            HideLibrary(this, new());
            const string name = "Nuit étoilée";
            var group = Enumerable.Range(1, 6).Select(n => loop with
            {
                By = new Credit("StageCue", 9000 + n, "StageCue originals", "", ""),
                Song = name, Title = "Sky " + n, Tags = "stars"
            }).ToArray();
            StageCue.Show.Write(Path.Combine(loops, "originals.json"), group);
            foreach (var x in group) File.Copy(demo.PathOf(demo.Cues.First().File), stock.LoopFile(x.By));
            OpenLibrary(this, new());
            Providers.SelectedIndex = 6;
            await until(() => posterViews.Count == 5 && posterViews.Values.All(x => x.Source != null));
            check(LibrarySong == name && UseSong.IsVisible && PageNext.IsEnabled && results!.Items.All(x => x.Offline && !x.Demo),
                "the song collection lists its own installed loops in order with offline posters");
            var source = group[0].By with { SourcePage = "https://esawebb.org/images/test/", Creator = "Observatory team" };
            var credits = new DockPanel();
            Credits(credits, source);
            check(credits.Children.Count == 2 && ((Button)credits.Children[0]).ToolTip.ToString()!.Contains(source.Creator),
                "adapted Webb loops display the image credit and licence links");
            Term.Text = "Nuit etoilee"; await RunSearch(2);
            check(results!.Items.Single().Title == "Sky 6", "unaccented title search reaches the final song page");
            var current = transport.Live;
            UseSong.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(!library && selected?.Name == name && selected.Clips.Select(x => x.Name).SequenceEqual(group.Select(x => x.Title))
                && show.Missing().Length == 0 && transport.Live == current, "add the whole song from a filtered page without taking a cue");
            int songCount = show.Songs.Count;
            OpenLibrary(this, new());
            check(LibrarySong == name && UseSong.Content as string == "Show in setlist", "selected song reopens its named collection");
            UseSong.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            check(!library && show.Songs.Count == songCount && selected?.Name == name, "reusing a collection preserves existing scene edits");
            var concert = group[0] with { By = group[0].By with { Id = 86001 }, Song = "Concert" };
            StageCue.Show.Write(Path.Combine(loops, "concert.json"), new[] { concert });
            File.Copy(demo.PathOf(demo.Cues.First().File), stock.LoopFile(concert.By));
            check(stock.InstalledLoops().First().By == concert.By && stock.InstalledLoops(name).Count == group.Length
                && stock.InstalledLoops(concert.Song).Single().By == concert.By,
                "bundled concert clips and user-installed song collections coexist");
        }
        finally
        {
            if (library) ShutdownLibrary();
            await previewCleanup;
            Load(demo, true);
            for (int i = 0; i < 35 && Directory.Exists(dir); i++)
            {
                await Task.Delay(100);
                try { Directory.Delete(dir, true); } catch (IOException) when (i < 34) { }
            }
        }
    }
}
