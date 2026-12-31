using System.IO.Compression;
using System.Text.Json;

namespace StageCue;

internal static class ZipChecks
{
    internal static void Run(string scratch, Action<bool, string> check)
    {
        string imports = Path.Combine(scratch, "Imports");
        string Pack(string title, params (string Path, string Contents)[] files)
        {
            string path = Path.Combine(scratch, title + ".zip");
            using var zip = ZipFile.Open(path, ZipArchiveMode.Create);
            foreach (var (name, contents) in files)
            {
                using var text = new StreamWriter(zip.CreateEntry(name, CompressionLevel.NoCompression).Open());
                text.Write(contents);
            }
            return path;
        }
        ZipImports.Result Read(string zip) => ZipImports.Import(zip, imports, (_, _) => { }, CancellationToken.None);
        var show = new Show
        {
            Name = "Test performance",
            Songs = [new Song { Name = "Song", Track = "Media/song.wav", Clips = [
                new Clip { Name = "Scene", File = "Media/Étoile.mp4", Layers = [new Layer { File = "Media/Light.png" }] }
            ] }]
        };
        string data = JsonSerializer.Serialize(show, Show.Json);
        string pack = Pack("Portable", ("Release/Demo/show.json", "ignore"),
            ("Release/Midnight/show.json", data), ("Release/Midnight/Media/Étoile.mp4", "clip"),
            ("Release/Midnight/Media/Light.png", "layer"), ("Release/Midnight/Media/song.wav", "audio"),
            ("Release/StageCue.exe", "ignore"), ("Release/Midnight/Media/start.cmd", "ignore"));
        var first = Read(pack);
        check(!first.Existing && !first.Bank && first.Show.Missing().Length == 0 &&
            first.Show.Cues.Single().Layers.Count == 1 && first.Show.Files.Count() == 3 &&
            Directory.GetFiles(first.Show.Folder, "*", SearchOption.AllDirectories).Length == 4,
            "ZIP opens the nested show with audio and layers, skipping demo and executables");
        first.Show.Name = "Edited"; first.Show.Save();
        string renamed = Path.Combine(scratch, "Downloaded again.zip");
        File.Copy(pack, renamed);
        var reopened = Read(renamed);
        check(reopened.Existing && reopened.Show.Name == "Edited" && reopened.Show.Manifest == first.Show.Manifest,
            "ZIP reopens saved edits even after renaming the source archive");
        File.Delete(pack);
        check(Show.Load(first.Show.Manifest).Missing().Length == 0, "ZIP copy stays usable without the download");

        var clips = Read(Pack("Two folders", ("One/Clip.mp4", "one"), ("Two/Clip.mp4", "two"), ("notes.txt", "ignore")));
        check(clips.Show.Songs.Count == 2 && clips.Show.Files.Count() == 2 &&
            clips.Show.Files.Select(f => File.ReadAllText(clips.Show.PathOf(f))).SequenceEqual(["one", "two"]),
            "ZIP of loose clips creates songs and keeps matching basenames distinct");
        var bank = Pack("Library", ("show.json", data), ("Clip list.csv", "File"),
            ("Media/Étoile.mp4", "clip"), ("Media/Light.png", "layer"), ("Media/song.wav", "audio"));
        check(Read(bank).Bank && Read(bank).Bank && ZipImports.Manifests(imports).Length == 3,
            "ZIP bank remains a collection on reimport with one saved copy");

        void Reject(string path, string why)
        {
            try { Read(path); throw new Exception("Accepted " + why); }
            catch (InvalidDataException) { check(true, "ZIP rejects " + why); }
        }
        Reject(Pack("Traversal", ("../escape.mp4", "no")), "paths outside the working folder");
        Reject(Pack("Devices", ("CON.mp4", "no")), "reserved filenames");
        Reject(Pack("Ambiguous", ("a.mp4", "1"), ("A.mp4", "2")), "case collisions");
        Reject(Pack("Missing", ("show.json", data)), "a show missing its media");
        Reject(Pack("Empty", ("unrelated.txt", "ignore")), "unrelated archives");
        string corrupt = Pack("Corrupt", ("test.mp4", "test video"));
        var bytes = File.ReadAllBytes(corrupt);
        bytes[30 + "test.mp4".Length] ^= 1;
        File.WriteAllBytes(corrupt, bytes);
        Reject(corrupt, "corrupted media");
        using var cancel = new CancellationTokenSource();
        try
        {
            ZipImports.Import(Pack("Cancelled", ("test.mov", "video")), imports,
                (_, fraction) => { if (fraction > .25) cancel.Cancel(); }, cancel.Token);
            throw new Exception("Cancel was ignored");
        }
        catch (OperationCanceledException) { }
        check(Directory.GetDirectories(imports).Length == 3 && !File.Exists(Path.Combine(imports, "escape.mp4")),
            "cancelled and failed imports leave no visible or partial packs");
    }
}
