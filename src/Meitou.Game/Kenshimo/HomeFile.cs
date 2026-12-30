using System.Text.Json;
using Meitou.Content;
using Meitou.Data.Ui;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// A town of the title's map.
/// </summary>
/// <param name="Name">The town's name, as the server's starting towns begin with it.</param>
/// <param name="Note">The line under the name: an English text of the catalogues.</param>
/// <param name="X">Where it is in the world, east.</param>
/// <param name="Z">Where it is in the world, south.</param>
/// <param name="SafeMeters">The radius of its safe zone.</param>
/// <param name="Start">Whether a new player can begin there.</param>
/// <param name="NoteLeft">Whether its name goes to the left of its mark.</param>
/// <param name="NoteUp">Whether its name goes higher, clear of a road beside it.</param>
sealed record HomeTown(string Name, string Note, float X, float Z, float SafeMeters, bool Start = false, bool NoteLeft = false, bool NoteUp = false);

/// <summary>
/// A tip of the loading screen.
/// </summary>
/// <param name="Title">What it is about: an English text of the catalogues.</param>
/// <param name="Text">The tip: an English text of the catalogues.</param>
sealed record HomeTip(string Title, string Text);

/// <summary>
/// How long the loading pictures take to draw themselves, in seconds, however quick the load is; 0 draws them as fast as it goes.
/// </summary>
/// <param name="DrawSeconds">The drawing on the way into the world.</param>
/// <param name="WalkSeconds">The walk on the way to the title.</param>
sealed record HomeLoading(double DrawSeconds, double WalkSeconds);

/// <summary>
/// What <c>kenshimo.json</c> says: the one server this client plays on, the towns and roads of the title's map and the loading screen's tips. The file beside the executable is the
/// shipped one; one in the data folder replaces the keys it has.
/// </summary>
sealed class HomeFile
{
    /// <summary>
    /// The file's name, in either folder.
    /// </summary>
    const string FileName = "kenshimo.json";

    /// <summary>
    /// The notes of the shipped towns: read from the file, so the build finds them here.
    /// </summary>
    internal static readonly string[] Notes =
    [
        Loc.Mark("Holy capital"), Loc.Mark("Holy Nation"), Loc.Mark("No man's land"), Loc.Mark("Shek Kingdom"), Loc.Mark("Shek capital"),
    ];

    /// <summary>
    /// The shipped tips, for the build as <see cref="Notes"/>.
    /// </summary>
    internal static readonly string[] TipTexts =
    [
        Loc.Mark("Safe zones"), Loc.Mark("Inside a town's circle no player can attack or rob you. Outside of it, they can."),
        Loc.Mark("Two trades"), Loc.Mark("Type /oficios and choose two. You will learn the others much more slowly."),
        Loc.Mark("Every town, its market"),
        Loc.Mark("What is sold in Squin is picked up in Squin. Carrying goods from one town to another pays."),
        Loc.Mark("Self-defence"), Loc.Mark("If someone attacks you, you can strike back for two minutes, even inside a town."),
        Loc.Mark("Prison ends"), Loc.Mark("Nobody spends more than two hours in a cell, whatever the price on their head."),
    ];

    /// <summary>
    /// The files hold comments.
    /// </summary>
    static readonly JsonSerializerOptions Json = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.CamelCase,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    /// <summary>
    /// The server's address, <c>host:port</c>.
    /// </summary>
    public string? Server { get; init; }

    /// <summary>
    /// The map's towns.
    /// </summary>
    public HomeTown[]? Towns { get; init; }

    /// <summary>
    /// The map's roads, each a list of points (x, z) in the world.
    /// </summary>
    public float[][][]? Roads { get; init; }

    /// <summary>
    /// The loading screen's tips.
    /// </summary>
    public HomeTip[]? Tips { get; init; }

    /// <summary>
    /// The loading pictures' pace.
    /// </summary>
    public HomeLoading? Loading { get; init; }

    /// <summary>
    /// The data folder's file over the shipped one. A file that does not read is named in the log and left out.
    /// </summary>
    internal static HomeFile Load()
    {
        var own = Read(DataFolder.Folder(FileName));
        var shipped = Read(Path.Combine(AppContext.BaseDirectory, FileName));
        return new()
        {
            Server = own?.Server ?? shipped?.Server ?? "127.0.0.1",
            Towns = own?.Towns ?? shipped?.Towns ?? [],
            Roads = own?.Roads ?? shipped?.Roads ?? [],
            Tips = own?.Tips ?? shipped?.Tips ?? [],
            Loading = own?.Loading ?? shipped?.Loading,
        };
    }

    /// <summary>
    /// The file at <paramref name="path"/>; null when there is none or it does not read.
    /// </summary>
    static HomeFile? Read(string path)
    {
        if (!File.Exists(path)) return null;

        try
        {
            return JsonSerializer.Deserialize<HomeFile>(File.ReadAllText(path), Json);
        }
        catch (Exception e) when (e is JsonException or IOException or UnauthorizedAccessException)
        {
            Console.Error.WriteLine($"kenshimo  {path}: {e.Message}; left out");
            return null;
        }
    }
}
