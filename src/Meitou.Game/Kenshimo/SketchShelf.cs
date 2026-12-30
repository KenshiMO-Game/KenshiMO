using System.Diagnostics;
using System.IO.Compression;
using Meitou.Content;
using Meitou.Data.Textures;
using Meitou.Game.Rendering;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// The drawings of the game's loading pictures (<see cref="SketchMaker"/>), kept in the data folder's <c>loading</c>. Those missing are made one by one
/// on a thread of low priority the first time the game runs, and again when a mod changes a picture; each can be shown as soon as it is there.
/// </summary>
sealed class SketchShelf
{
    /// <summary>
    /// The pictures that make a good drawing, how much lighter each is read, and whether its black ground is left as paper. The rest of the game's have
    /// its logo or are too dark.
    /// </summary>
    static readonly (string Name, float Gain, bool DarkGround)[] Pictures =
    [
        ("loading_screen1.dds", 1.5f, true), ("loading_screen6.dds", 1, false), ("loading_screen9.dds", 1.05f, false),
        ("loading_screen2.dds", 1, false), ("loading_screen3.dds", 0.95f, false), ("loading_screen10.dds", 1.25f, false),
    ];

    /// <summary>
    /// Part of the files' names: another number after a change of the drawings has them made again.
    /// </summary>
    const int Version = 1;

    /// <summary>
    /// The kept files' extension.
    /// </summary>
    const string Extension = ".sketch";

    /// <summary>
    /// The files that can be shown, added to by the maker's thread.
    /// </summary>
    readonly List<string> _ready = [];

    /// <summary>
    /// Guards <see cref="_ready"/>.
    /// </summary>
    readonly Lock _lock = new();

    /// <summary>
    /// The file given last: another is given next when there is one.
    /// </summary>
    string? _last;

    /// <summary>
    /// Finds the drawings already made of the pictures <paramref name="resolve"/> finds, and starts making the rest.
    /// </summary>
    internal SketchShelf(Func<string, string?> resolve)
    {
        string folder = DataFolder.Folder("loading");
        var wanted = Pictures
            .Select(p => (Picture: p, Source: resolve(p.Name)))
            .Where(w => w.Source is not null)
            .Select(w => (w.Picture, Source: w.Source!, File: Path.Combine(folder, FileName(w.Picture.Name, w.Source!))))
            .ToArray();
        _ready.AddRange(wanted.Select(w => w.File).Where(File.Exists));

        var missing = wanted.Where(w => !File.Exists(w.File)).ToArray();
        if (missing.Length == 0) return;

        var thread = new Thread(() =>
        {
            RemoveOld(folder, [.. wanted.Select(w => w.File)]);
            foreach (var (picture, source, file) in missing)
                if (!Make(source, file, picture.Gain, picture.DarkGround)) return;
        })
        { IsBackground = true, Priority = ThreadPriority.BelowNormal, Name = "Loading sketches" };
        thread.Start();
    }

    /// <summary>
    /// The name of the drawing of <paramref name="picture"/>, which changes with the file <paramref name="source"/> it is made from.
    /// </summary>
    static string FileName(string picture, string source)
    {
        var info = new FileInfo(source);
        return FormattableString.Invariant($"{Path.GetFileNameWithoutExtension(picture)}-{info.Length:x}-{info.LastWriteTimeUtc.Ticks:x}-{Version}{Extension}");
    }

    /// <summary>
    /// Deletes the drawings of pictures that are no longer the game's.
    /// </summary>
    static void RemoveOld(string folder, string[] wanted)
    {
        if (!Directory.Exists(folder)) return;

        try
        {
            foreach (string file in Directory.EnumerateFiles(folder, "*" + Extension).Except(wanted).ToArray()) File.Delete(file);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"kenshimo  old loading drawings: {e.Message}");
        }
    }

    /// <summary>
    /// Makes and keeps one drawing; false when it could not, which the log names.
    /// </summary>
    bool Make(string source, string file, float gain, bool darkGround)
    {
        try
        {
            long start = Stopwatch.GetTimestamp();
            var sketch = SketchMaker.Make(TextureLoader.LoadFile(source, allMips: false).Levels[0], gain, darkGround);
            Directory.CreateDirectory(Path.GetDirectoryName(file)!);
            AtomicFile.Write(file, temp => Write(sketch, temp));
            lock (_lock) _ready.Add(file);
            Console.WriteLine($"kenshimo  drew {Path.GetFileName(source)} in {Stopwatch.GetElapsedTime(start).TotalSeconds:0.0} s");
            return true;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException or OutOfMemoryException)
        {
            Console.Error.WriteLine($"kenshimo  the loading drawing of {Path.GetFileName(source)}: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// The file of a drawing to show now, any but the last when there are more; null while none is made.
    /// </summary>
    internal string? Next()
    {
        lock (_lock)
        {
            string[] others = [.. _ready.Where(file => file != _last)];
            if (others.Length == 0) return _ready.FirstOrDefault();

            return _last = others[Random.Shared.Next(others.Length)];
        }
    }

    /// <summary>
    /// Writes the five channels a drawing uses, one after another, compressed.
    /// </summary>
    static void Write(Sketch sketch, string file)
    {
        using var stream = new ZLibStream(File.Create(file), CompressionLevel.Optimal);
        foreach (var (image, channel) in Channels(sketch))
        {
            var plane = new byte[SketchField.Count];
            for (int i = 0; i < plane.Length; i++) plane[i] = image.Pixels[i * 4 + channel];
            stream.Write(plane);
        }
    }

    /// <summary>
    /// Reads the drawing in <paramref name="file"/>; null when it cannot, and then it is not given again.
    /// </summary>
    internal Sketch? Read(string file)
    {
        try
        {
            using var stream = new ZLibStream(File.OpenRead(file), CompressionMode.Decompress);
            var sketch = new Sketch(new(SketchField.Width, SketchField.Height), new(SketchField.Width, SketchField.Height));
            var plane = new byte[SketchField.Count];
            foreach (var (image, channel) in Channels(sketch))
            {
                stream.ReadExactly(plane);
                for (int i = 0; i < plane.Length; i++) image.Pixels[i * 4 + channel] = plane[i];
            }

            return sketch;
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException)
        {
            Console.Error.WriteLine($"kenshimo  {file}: {e.Message}");
            lock (_lock) _ready.Remove(file);
            return null;
        }
    }

    /// <summary>
    /// The channels a drawing uses, in the order of the file.
    /// </summary>
    static (RgbaImage Image, int Channel)[] Channels(Sketch sketch) =>
        [(sketch.Layers, 0), (sketch.Layers, 1), (sketch.Times, 0), (sketch.Times, 1), (sketch.Times, 2)];
}
