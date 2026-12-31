using System.IO.Compression;
using System.IO.Hashing;
using System.Security.Cryptography;
using System.Text.RegularExpressions;

namespace StageCue;

// Each ZIP has a stable working copy. Saving edits never writes back into a download.
internal static class ZipImports
{
    const long MaxBytes = 32L << 30;
    const int MaxEntries = 10000;
    internal static string Root => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "StageCue", "Imports");
    internal sealed record Result(Show Show, bool Bank, bool Existing);
    internal static string[] Manifests(string root)
    {
        try
        {
            if (!Directory.Exists(root)) return [];
            return Directory.EnumerateDirectories(root, "pack-*")
                .Select(d => Path.Combine(d, "show.json")).Where(File.Exists)
                .OrderByDescending(File.GetLastWriteTimeUtc).ToArray();
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return []; }
    }

    static bool Visual(string name) => Layer.IsImage(name) || Path.GetExtension(name).ToLowerInvariant() is ".mp4" or ".mov" or ".m4v";
    static bool Audio(string name) => Path.GetExtension(name).ToLowerInvariant() is ".wav" or ".mp3" or ".m4a" or ".aif" or ".aiff";

    static void ValidatePart(string part)
    {
        if (string.IsNullOrWhiteSpace(part) || part.EndsWith('.') || part.EndsWith(' ') ||
            part.Length > 255 || part.IndexOfAny(Path.GetInvalidFileNameChars()) >= 0 ||
            Regex.IsMatch(part, @"^(CON|NUL|AUX|PRN|CONIN\$|CONOUT\$|COM[0-9¹²³]|LPT[0-9¹²³]) *(?:\.|$)",
                RegexOptions.IgnoreCase | RegexOptions.CultureInvariant))
            throw new InvalidDataException("Invalid file or folder name in ZIP.");
    }

    static Dictionary<string, ZipArchiveEntry> Index(ZipArchive zip)
    {
        if (zip.Entries.Count > MaxEntries) throw new InvalidDataException("Choose a ZIP with at most 10,000 entries.");
        var files = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
        foreach (var entry in zip.Entries)
        {
            var path = entry.FullName.Replace('\\', '/');
            if (path.Length > 1024) throw new InvalidDataException("A path inside this ZIP is too long.");
            foreach (var part in path.TrimEnd('/').Split('/')) ValidatePart(part);
            if (path.EndsWith('/') || path.StartsWith("__MACOSX/") || Path.GetFileName(path).StartsWith("._")) continue;
            if (!files.TryAdd(path, entry)) throw new InvalidDataException($"Duplicate ZIP entry • {path}");
        }
        return files;
    }

    static string? Manifest(Dictionary<string, ZipArchiveEntry> files)
    {
        var all = files.Keys.Where(k => Path.GetFileName(k).Equals("show.json", StringComparison.OrdinalIgnoreCase)).ToArray();
        // Portable builds include a bundled demo alongside the event. Never install code from a media ZIP.
        var shows = all.Where(k => !("/" + k).EndsWith("/Demo/show.json", StringComparison.OrdinalIgnoreCase)).ToArray();
        if (shows.Length == 0) shows = all;
        if (shows.Length > 1) throw new InvalidDataException("This ZIP contains several shows. Choose a separate ZIP for each show.");
        return shows.SingleOrDefault();
    }

    static Show LooseClips(string title, Dictionary<string, ZipArchiveEntry> files,
        string manifest, Dictionary<string, ZipArchiveEntry> media)
    {
        var show = new Show { Name = title, Manifest = manifest, Reactive = false };
        foreach (var folder in files.Keys.Where(Visual).GroupBy(k => Path.GetDirectoryName(k) ?? ""))
        {
            var song = new Song { Name = folder.Key.Length == 0 ? title : Path.GetFileName(folder.Key) };
            foreach (var path in folder)
            {
                var name = Path.GetFileNameWithoutExtension(path);
                if (string.IsNullOrWhiteSpace(name)) throw new InvalidDataException("A clip has no filename.");
                var file = "Media/" + Path.GetFileName(path);
                for (int n = 2; media.ContainsKey(file); n++) file = $"Media/{name} ({n}){Path.GetExtension(path)}";
                media.Add(file, files[path]);
                song.Clips.Add(new Clip { Name = name, File = file });
            }
            show.Songs.Add(song);
        }
        if (show.Songs.Count == 0) throw new InvalidDataException("This ZIP needs a StageCue show or supported videos or images.");
        show.Save();
        return show;
    }

    static void Extract(ZipArchiveEntry entry, string destination, byte[] buffer, CancellationToken cancel, Action<int> advance)
    {
        using var input = entry.Open();
        using var output = new FileStream(destination, FileMode.CreateNew, FileAccess.Write, FileShare.None);
        var crc = new Crc32();
        long left = entry.Length;
        for (;;)
        {
            cancel.ThrowIfCancellationRequested();
            int n = input.Read(buffer);
            if (n == 0) break;
            if ((left -= n) < 0) throw new InvalidDataException("Unexpected file size in ZIP.");
            crc.Append(buffer.AsSpan(0, n));
            output.Write(buffer, 0, n);
            advance(n);
        }
        if (left != 0 || crc.GetCurrentHashAsUInt32() != entry.Crc32)
            throw new InvalidDataException($"Damaged ZIP entry • {entry.Name}. Download the ZIP again.");
    }

    internal static Result Import(string file, string root, Action<string, double> report, CancellationToken cancel)
    {
        using var source = File.OpenRead(file);
        byte[] buffer = new byte[256 * 1024];
        using var digest = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        while (true)
        {
            cancel.ThrowIfCancellationRequested();
            int n = source.Read(buffer);
            if (n == 0) break;
            digest.AppendData(buffer, 0, n);
            report("Checking ZIP", .25 * source.Position / source.Length);
        }
        var folder = Path.Combine(root, "pack-" + Convert.ToHexString(digest.GetHashAndReset()));
        var destination = Path.Combine(folder, "show.json");
        if (File.Exists(destination))
        {
            var saved = Show.Load(destination);
            if (saved.Missing().Length != 0) throw new InvalidDataException("The saved import has missing media. Check its files in " + folder);
            report("Already imported", 1);
            return new(saved, File.Exists(Path.Combine(folder, ".bank")), true);
        }

        source.Position = 0;
        using var zip = new ZipArchive(source, ZipArchiveMode.Read);
        var files = Index(zip);
        string? key = Manifest(files);
        var work = Directory.CreateDirectory(Path.Combine(root, ".pending-" + Guid.NewGuid().ToString("N"))).FullName;
        try
        {
            var manifest = Path.Combine(work, "show.json");
            Directory.CreateDirectory(Path.Combine(work, "Media"));
            var media = new Dictionary<string, ZipArchiveEntry>(StringComparer.OrdinalIgnoreCase);
            bool bank = false;
            Show show;
            if (key == null)
                show = LooseClips(Path.GetFileNameWithoutExtension(file), files, manifest, media);
            else
            {
                if (files[key].Length > 32 << 20) throw new InvalidDataException("The show file exceeds 32 MB.");
                Extract(files[key], manifest, buffer, cancel, _ => { });
                show = Show.Load(manifest);
                string prefix = key[..^"show.json".Length];
                bank = files.ContainsKey(prefix + "Clip list.csv");
                if (show.Cues.SelectMany(c => c.Files).Any(f => !Visual(f)) ||
                    show.Songs.Any(s => s.Track != null && !Audio(s.Track)))
                    throw new InvalidDataException("Unsupported show media type in ZIP.");
                foreach (string relative in show.Files)
                {
                    var path = relative.Replace('\\', '/');
                    ValidatePart(Path.GetFileName(path));
                    if (!files.TryGetValue(prefix + path, out var entry))
                        throw new InvalidDataException($"Missing from ZIP • {path}");
                    media.TryAdd(path, entry);
                }
            }

            long total = 0, done = 0;
            foreach (var entry in media.Values)
            {
                if (entry.Length <= 0 || entry.Length > MaxBytes - total)
                    throw new InvalidDataException("An empty file was found or the ZIP exceeds 32 GB of media.");
                total += entry.Length;
            }
            var disk = new DriveInfo(Path.GetPathRoot(work)!);
            if (disk.AvailableFreeSpace < total + (32 << 20))
                throw new IOException($"Free at least {total / 1073741824.0 + .04:F2} GB on {disk.Name} to open this ZIP.");
            foreach (var (relative, entry) in media)
            {
                // Only validated show paths or single, validated filenames can reach the disk.
                Extract(entry, show.PathOf(relative), buffer, cancel,
                    n => report(entry.Name, .25 + .75 * (done += n) / total));
            }
            if (show.Missing().Length != 0) throw new InvalidDataException("The ZIP did not contain all required media.");
            if (bank) File.WriteAllText(Path.Combine(work, ".bank"), "");
            cancel.ThrowIfCancellationRequested();
            Directory.Move(work, folder);
            show.Manifest = destination;
            return new(show, bank, false);
        }
        finally
        {
            if (Directory.Exists(work)) Directory.Delete(work, true);
        }
    }
}
