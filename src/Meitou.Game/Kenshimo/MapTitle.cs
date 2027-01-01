using System.Diagnostics;
using System.Globalization;
using System.Numerics;
using Meitou.Data.Textures;
using Meitou.Data.Ui;
using Meitou.Game.Multiplayer;
using Meitou.Game.Rendering.Ui;
using Meitou.Game.Title;
using Meitou.Game.Ui;
using Meitou.Game.Ui.Hud;
using Meitou.Localisation;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// KenshiMO's title: the world map with the towns, the roads and the safe zones. The dark plate enters the home server (<see cref="HomeServer"/>) where the
/// player left off, or in the town a new player picks on the map; the column at the left has singleplayer and the rest. Sizes are those of a 1600x900
/// frame; other shapes show more of the map. The title layout's buttons stay in place, invisible, as the hit targets, as in <see cref="TitleMenu"/>.
/// </summary>
sealed class MapTitle(PlayerInterface player)
{
    #region Buttons

    /// <summary>
    /// The buttons this title adds to the layout's own: into the singleplayer column, out of it and the towns a new player can start in.
    /// </summary>
    const string SingleplayerButton = "HomeSingleplayer", BackButton = "HomeBack", TownButton = "HomeTown";

    /// <summary>
    /// How many starting towns the layout has buttons for.
    /// </summary>
    const int MaxStarts = 8;

    /// <summary>
    /// The added buttons' names, for the layout (<see cref="MultiplayerLayouts.WithTitleButton"/>).
    /// </summary>
    internal static readonly string[] Widgets =
        [SingleplayerButton, BackButton, .. Enumerable.Range(0, MaxStarts).Select(i => TownButton + i.ToString(CultureInfo.InvariantCulture))];

    /// <summary>
    /// The columns: the title's, and singleplayer's.
    /// </summary>
    static readonly (string Widget, string Caption)[] Main =
    [
        (SingleplayerButton, Loc.Mark("Singleplayer")), ("OptionsButton", "Options"), ("CreditsButton", "Credits"), ("ExitButton", "Exit"),
    ],
    Singleplayer =
    [
        ("ContinueButton", "Continue"), ("NewGameButton", "New game"), ("LoadGameButton", "Load game"), ("ImportGameButton", "Import game"),
        ("ReplaysButton", "Replays"), (BackButton, Loc.Mark("Back")),
    ];

    /// <summary>
    /// Whether the column shows singleplayer's buttons.
    /// </summary>
    bool _singleplayer;

    /// <summary>
    /// The home server.
    /// </summary>
    HomeServer Home => player.Home!;

    /// <summary>
    /// The towns a new player can pick; none for a player who has a character.
    /// </summary>
    HomeTown[] Starts => Home.LastVisit is null ? [.. (Home.File.Towns ?? []).Where(t => t.Start).Take(MaxStarts)] : [];

    /// <summary>
    /// The column's buttons now.
    /// </summary>
    IEnumerable<(string Widget, string Caption)> Column() => (_singleplayer ? Singleplayer : Main).Where(entry => entry.Widget switch
    {
        "ContinueButton" => player.Frontend.ContinueSlot is not null,
        "ImportGameButton" => !player.NativeMeitouHud,   // The Meitou load window has the import.
        _ => true,
    });

    /// <summary>
    /// Does what the title button <paramref name="widget"/> does here; false for one that works as in the other titles.
    /// </summary>
    internal bool Action(string widget)
    {
        switch (widget)
        {
            case SingleplayerButton: _singleplayer = true; return true;
            case BackButton: _singleplayer = false; return true;
            case MultiplayerLayouts.TitleButton: Home.Enter(); return true;
        }

        if (!widget.StartsWith(TownButton, StringComparison.Ordinal)) return false;

        int index = Array.IndexOf(Widgets, widget) - Array.IndexOf(Widgets, TownButton + "0");
        if (Starts.ElementAtOrDefault(index) is { } town) Home.StartTown = town;
        return true;
    }

    /// <summary>
    /// Esc: gives up a join under way (its queue too), else leaves the singleplayer column; false when there is neither.
    /// </summary>
    internal bool Back()
    {
        if (Home.Joining)
        {
            Home.Enter();
            return true;
        }

        bool open = _singleplayer;
        _singleplayer = false;
        return open;
    }

    /// <summary>
    /// Shows and places the buttons of now, and hides the rest.
    /// </summary>
    internal void Bind(UiBindings b)
    {
        var at = new Dictionary<string, UiRect>(StringComparer.Ordinal) { [MultiplayerLayouts.TitleButton] = Plate() };
        foreach (var (widget, _, place) in PlacedColumn()) at[widget] = place;

        var starts = Starts;
        for (int i = 0; i < starts.Length; i++) at[TownButton + i.ToString(CultureInfo.InvariantCulture)] = TownArea(starts[i]);

        foreach (string widget in TitleMenu.TitleCaptions.Select(c => c.Widget).Concat(Widgets))
        {
            if (!at.TryGetValue(widget, out var place))
            {
                b.Hidden.Add(widget);
                continue;
            }

            b.Hidden.Remove(widget);
            b.Positions[widget] = place;
            FrontendScreens.Enable(b, widget);
        }

        b.Properties[MultiplayerLayouts.TitleButton] = new Dictionary<string, string> { ["DefaultAction"] = "true" };
    }

    #endregion

    #region Places

    /// <summary>
    /// The map pixel at the frame's corner.
    /// </summary>
    static readonly Vector2 MapCorner = new(MapTitleArt.FrameLeft, MapTitleArt.FrameTop);

    /// <summary>
    /// The plate's size and its place when nothing on the map says another.
    /// </summary>
    const float PlateWidth = 372, PlateHeight = 96, PlateLeft = 1172;

    /// <summary>
    /// The size of the column's text and the distance between its lines, its left and its bottom.
    /// </summary>
    const float ColumnText = 36, ColumnPitch = 49, ColumnLeft = 68, ColumnBottom = 60;

    /// <summary>
    /// The frame's scale: 1 at 1600x900.
    /// </summary>
    float Scale => MathF.Min(player.Width / 1600f, player.Height / 900f);

    /// <summary>
    /// The top of the 1600x900 frame, centred in a taller window.
    /// </summary>
    float Top => (player.Height - 900 * Scale) / 2;

    /// <summary>
    /// The map pixels the window shows.
    /// </summary>
    UiRect Shown()
    {
        float pixels = MapTitleArt.Zoom / Scale;
        return new(MapCorner.X, MapCorner.Y - Top * pixels, player.Width * pixels, player.Height * pixels);
    }

    /// <summary>
    /// Where on the screen a world position is.
    /// </summary>
    Vector2 OnScreen(float x, float z) => (MapTitleArt.OnMap(x, z) - MapCorner) * (Scale / MapTitleArt.Zoom) + new Vector2(0, Top);

    /// <summary>
    /// Where the plate leads: the player's last place, else the chosen town; null when it is not on the part of the map that shows clear of the column.
    /// </summary>
    Vector2? Mark()
    {
        Vector2? at = Home.LastVisit is { } visit ? OnScreen(visit.X, visit.Z)
            : Home.StartTown is { } town ? OnScreen(town.X, town.Z)
            : null;
        float s = Scale;
        bool seen = at is { } p && p.X > 430 * s && p.X < player.Width - 40 * s && p.Y > 40 * s && p.Y < player.Height - 40 * s
            && !(p.X > ProfileFrame.X - 20 * s && p.Y > ProfileFrame.Y - 20 * s);
        return seen ? at : null;
    }

    /// <summary>
    /// The plate that enters the server: beside its mark, or under or over one too near the right edge.
    /// </summary>
    UiRect Plate()
    {
        float s = Scale, width = PlateWidth * s, height = PlateHeight * s, lowest = ProfileFrame.Y - 24 * s - height;
        if (Mark() is not { } mark) return new(PlateLeft * s, Top + 402 * s, width, height);

        if (mark.X + 40 * s < PlateLeft * s)
            return new(PlateLeft * s, Math.Clamp(mark.Y - 54 * s, 150 * s, lowest), width, height);

        float left = Math.Min(mark.X - width / 2, player.Width - 56 * s - width);
        return new(left, mark.Y < player.Height / 2f ? mark.Y + 64 * s : Math.Min(mark.Y - 64 * s - height, lowest), width, height);
    }

    /// <summary>
    /// The frame with who plays, in the bottom right corner, level with the column's last button.
    /// </summary>
    UiRect ProfileFrame => new(player.Width - 356 * Scale, player.Height - 146 * Scale, 300 * Scale, 90 * Scale);

    /// <summary>
    /// The column's buttons with their translated captions and places, the last at the bottom.
    /// </summary>
    IEnumerable<(string Widget, string Caption, UiRect At)> PlacedColumn()
    {
        var column = Column().ToArray();
        float s = Scale, top = player.Height - (ColumnBottom + column.Length * ColumnPitch) * s;
        for (int i = 0; i < column.Length; i++)
        {
            string caption = Loc.Tr(column[i].Caption);
            float width = player.MeasureBannerText(caption, ColumnText * s) is > 0 and var measured ? measured + 26 * s : 320 * s;
            yield return (column[i].Widget, caption, new(ColumnLeft * s, top + i * ColumnPitch * s, width, ColumnPitch * s));
        }
    }

    /// <summary>
    /// A town's name and note on the screen.
    /// </summary>
    UiRect TownLabel(HomeTown town)
    {
        const float width = 250, height = 48, gap = 18;
        var at = OnScreen(town.X, town.Z);
        float s = Scale;
        return new(town.NoteLeft ? at.X - (gap + width) * s : at.X + gap * s, at.Y - (height / 2 + (town.NoteUp ? 42 : 0)) * s, width * s, height * s);
    }

    /// <summary>
    /// The part of the screen that picks a town: its mark and its name.
    /// </summary>
    UiRect TownArea(HomeTown town)
    {
        const float reach = 26;
        float s = Scale;
        var at = OnScreen(town.X, town.Z);
        float width = Math.Max(player.MeasureBannerText(town.Name, 27 * s), 90 * s) + (18 + reach) * s;
        return new(town.NoteLeft ? at.X + reach * s - width : at.X - reach * s, at.Y - reach * s, width, 2 * reach * s);
    }

    #endregion

    #region Pictures

    /// <summary>
    /// The title's pictures in the texture store.
    /// </summary>
    const string MapPicture = "kenshimo:map", VignettePicture = "kenshimo:vignette", ShadowPicture = "kenshimo:shadow",
        RingPicture = "kenshimo:ring", LinePicture = "kenshimo:line", WordmarkPicture = "kenshimo:wordmark", AvatarPicture = "kenshimo:avatar", FramePicture = "kenshimo:frame";

    /// <summary>
    /// The colours: the ink, the rust of what is chosen, the plate, its text and its note.
    /// </summary>
    static readonly Vector4 Ink = Hex(0x1b100c), Rust = Hex(0x93321d), Dark = Hex(0x1e1310), Light = Hex(0xeadfc6),
        Pale = Hex(0xc9bda2), Halo = Hex(0xe0d3b3) with { W = 0.55f };

    /// <summary>
    /// How far a town's halo reaches, and the shadow's blur.
    /// </summary>
    const float HaloReach = 2, ShadowBlur = 13;

    /// <summary>
    /// The avatar's side.
    /// </summary>
    const float AvatarSize = 66;

    /// <summary>
    /// The map under way on a worker, and the part it shows.
    /// </summary>
    (Task<RgbaImage> Print, UiRect Area)? _printing;

    /// <summary>
    /// The part of the map in the texture store, and since when it shows.
    /// </summary>
    (UiRect Area, long Since)? _map;

    /// <summary>
    /// Whether the map could not be printed: the title stays on plain paper.
    /// </summary>
    bool _mapFailed;

    /// <summary>
    /// The Steam user, read each time the pictures are made; null without Steam.
    /// </summary>
    SteamProfile? _steam;

    /// <summary>
    /// Whether the avatar shows a face; otherwise the name's first letter goes there.
    /// </summary>
    bool _hasFace;

    /// <summary>
    /// The scale the small pictures were made at; 0 for none.
    /// </summary>
    float _picturesScale;

    /// <summary>
    /// An opaque colour from its hexadecimal form.
    /// </summary>
    static Vector4 Hex(int rgb) => new((rgb >> 16) / 255f, (rgb >> 8 & 255) / 255f, (rgb & 255) / 255f, 1);

    /// <summary>
    /// The colour part of <paramref name="colour"/>.
    /// </summary>
    static Vector3 Rgb(Vector4 colour) => new(colour.X, colour.Y, colour.Z);

    /// <summary>
    /// Lets the title's pictures go while it is closed.
    /// </summary>
    internal void Release()
    {
        if (_picturesScale == 0 || player.UiTextures is not { } textures) return;

        foreach (string name in (string[])[MapPicture, VignettePicture, ShadowPicture, RingPicture, LinePicture, WordmarkPicture, AvatarPicture, FramePicture])
            if (textures.HasTexture(name)) textures.Forget(name);

        (_picturesScale, _map, _singleplayer) = (0, null, false);
    }

    /// <summary>
    /// Has the pictures made for the window's size: the small ones at once, the map on a worker.
    /// </summary>
    void MakePictures(UiTextureStore textures)
    {
        float s = Scale;
        if (_picturesScale != s)
        {
            _picturesScale = s;
            textures.SetImage(VignettePicture, MapTitleArt.Vignette(Rgb(Hex(0x3a2012))), srgb: false);
            textures.SetImage(ShadowPicture,
                MapTitleArt.Shadow((int)(PlateWidth * s), (int)(PlateHeight * s), (int)MathF.Ceiling(ShadowBlur * s), Rgb(Hex(0x3a2012))), srgb: false);
            textures.SetImage(RingPicture, MapTitleArt.Ring((int)MathF.Ceiling(40 * s), 15 * s, 5 * s), srgb: false);
            textures.SetImage(LinePicture, MapTitleArt.Line(), srgb: false);
            if (TitleLogo.Load("kenshimo-wordmark.png") is { } wordmark)
            {
                int width = (int)(430 * s);
                textures.SetImage(WordmarkPicture, MapTitleArt.Shrink(wordmark, width, width * wordmark.Height / wordmark.Width), srgb: false);
            }

            MakeProfile(textures);
        }

        if (_printing is { Print.IsCompleted: true } done) TakeMap(textures, done.Print, done.Area);
        else if (_printing is null && !_mapFailed && !Covers(_map?.Area, Shown())) PrintMap();
    }

    /// <summary>
    /// Has the frame of who plays made, and the Steam user's avatar in it.
    /// </summary>
    void MakeProfile(UiTextureStore textures)
    {
        float s = Scale;
        var avatar = ReadAvatar();
        _hasFace = avatar is not null;
        textures.SetImage(FramePicture, MapTitleArt.Cartouche((int)ProfileFrame.Width, (int)ProfileFrame.Height, s), srgb: false);
        textures.SetImage(AvatarPicture, MapTitleArt.Seal(avatar, (int)MathF.Ceiling(AvatarSize * s), s), srgb: false);
    }

    /// <summary>
    /// The Steam user's avatar; null when there is none or it cannot be read.
    /// </summary>
    RgbaImage? ReadAvatar()
    {
        _steam = SteamProfile.Find();
        if (_steam?.AvatarFile is not { } file) return null;

        try
        {
            return TextureLoader.LoadImage(File.ReadAllBytes(file));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or InvalidDataException or NotSupportedException)
        {
            Console.WriteLine($"title     the Steam avatar cannot be read: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Starts printing the part of the map the window shows, with some room.
    /// </summary>
    void PrintMap()
    {
        if (player.UiResolve?.Invoke("GUI_Map.dds") is not { } file)
        {
            _mapFailed = true;
            return;
        }

        var shown = Shown();
        const float room = 32;
        var area = new UiRect(MathF.Floor(shown.X - room), MathF.Floor(shown.Y - room), MathF.Ceiling(shown.Width + 2 * room), MathF.Ceiling(shown.Height + 2 * room));
        _printing = (Task.Run(() => MapTitleArt.Print(file, area, Home.File)), area);
    }

    /// <summary>
    /// Puts the finished map in the texture store; one that failed is named in the log.
    /// </summary>
    void TakeMap(UiTextureStore textures, Task<RgbaImage> print, UiRect area)
    {
        _printing = null;
        if (print.IsCompletedSuccessfully)
        {
            textures.SetImage(MapPicture, print.Result, srgb: false);
            _map = (area, _map?.Since ?? Stopwatch.GetTimestamp());
            return;
        }

        _mapFailed = true;
        Console.Error.WriteLine($"kenshimo  the title's map: {print.Exception?.GetBaseException().Message}");
    }

    /// <summary>
    /// Whether <paramref name="area"/> holds all of <paramref name="shown"/>.
    /// </summary>
    static bool Covers(UiRect? area, UiRect shown) => area is { } a && a.X <= shown.X && a.Y <= shown.Y
        && a.X + a.Width >= shown.X + shown.Width && a.Y + a.Height >= shown.Y + shown.Height;

    #endregion

    #region Drawing

    /// <summary>
    /// Draws the title under its own buttons, which only take the mouse, and under the credits when they run.
    /// </summary>
    internal void Draw(List<UiControl> controls)
    {
        if (player.UiTextures is not { } textures) return;

        MakePictures(textures);
        var art = new List<UiControl>();
        DrawPaper(art);
        DrawTowns(art);
        if (!player.Frontend.ShowCredits)
        {
            DrawHead(art);
            DrawProfile(art);
            DrawPlate(art);
            DrawColumn(art);
        }

        for (int i = 0; i < controls.Count; i++)
            if (controls[i].Type == "Button") controls[i] = TitleMenu.Hollow(controls[i]);

        controls.InsertRange(0, art);
    }

    /// <summary>
    /// The map, on bare paper until it is printed, and the darker edges.
    /// </summary>
    void DrawPaper(List<UiControl> art)
    {
        var window = new UiRect(0, 0, player.Width, player.Height);
        art.Add(Fill("HomePaper", window, new(MapTitleArt.Bare, 1)));
        if (_map is { } map)
        {
            var shown = Shown();
            var part = new UiRect((shown.X - map.Area.X) / map.Area.Width, (shown.Y - map.Area.Y) / map.Area.Height,
                shown.Width / map.Area.Width, shown.Height / map.Area.Height);
            float seen = player.NoAnimations ? 1 : Math.Clamp((float)Stopwatch.GetElapsedTime(map.Since).TotalSeconds / 0.4f, 0, 1);
            art.Add(Picture("HomeMap", window, MapPicture, new(1, 1, 1, seen), part: part));
        }

        art.Add(Picture("HomeVignette", window, VignettePicture, Vector4.One));
    }

    /// <summary>
    /// The towns' names; those a new player can pick light up under the mouse.
    /// </summary>
    void DrawTowns(List<UiControl> art)
    {
        float s = Scale;
        var starts = Starts;
        foreach (var town in Home.File.Towns ?? [])
        {
            var label = TownLabel(town);
            bool hovered = starts.Contains(town) && TownArea(town).Contains(player.Mouse.X, player.Mouse.Y);
            var ink = Vector4.Lerp(Ink, Rust, player.TitleMenu.TitleHover("HomeTown:" + town.Name, hovered));
            string align = town.NoteLeft ? "Right VCenter" : "Left VCenter";
            DrawOnMap(art, "HomeTownName:" + town.Name, label with { Height = 28 * s }, town.Name, 27 * s, ink, align, stamp: true);
            DrawOnMap(art, "HomeTownNote:" + town.Name, label with { Y = label.Y + 28 * s, Height = 20 * s }, Loc.Tr(town.Note), 15 * s, ink, align);
        }
    }

    /// <summary>
    /// The wordmark, the server's state and the map's scale.
    /// </summary>
    void DrawHead(List<UiControl> art)
    {
        float s = Scale;
        if (player.UiTextures!.HasTexture(WordmarkPicture))
            art.Add(Picture("HomeWordmark", new(64 * s, 64 * s, 430 * s, 96 * s), WordmarkPicture, Vector4.One));
        art.Add(Text("HomeState", new(68 * s, 184 * s, 480 * s, 26 * s), State(), 19 * s, Ink));

        float right = player.Width - 56 * s, bar = 1000 * MapTitleArt.PixelsPerMetre / MapTitleArt.Zoom * s, line = 2 * s;
        var scale = new UiRect(right - bar, 48 * s, bar, 7 * s);
        art.Add(Fill("HomeScaleBar", scale with { Y = scale.Y + scale.Height - line, Height = line }, Ink));
        art.Add(Fill("HomeScaleFrom", scale with { Width = line }, Ink));
        art.Add(Fill("HomeScaleTo", scale with { X = right - line, Width = line }, Ink));
        var note = new UiRect(right - 400 * s, 58 * s, 400 * s, 22 * s);
        DrawOnMap(art, "HomeScale", note, "1 km", 15 * s, Ink, "Right VCenter");
        DrawOnMap(art, "HomeScaleNote", note with { Y = note.Y + 22 * s }, Loc.Tr("Circles: safe zone"), 15 * s, Ink, "Right VCenter");
    }

    /// <summary>
    /// Who plays, in a label printed on the map: the avatar and name of the Steam user, over the name the server knows them by; that one alone
    /// without Steam.
    /// </summary>
    void DrawProfile(List<UiControl> art)
    {
        string plays = player.MultiplayerDialog.PlayerId, name = _steam?.Name ?? plays;
        if (name.Length == 0) return;

        float s = Scale, side = AvatarSize * s;
        var frame = ProfileFrame;
        var face = new UiRect(frame.X + 18 * s, frame.Y + (frame.Height - side) / 2, side, side);
        art.Add(Picture("HomeProfile", frame, FramePicture, Vector4.One));
        art.Add(Picture("HomeAvatar", face, AvatarPicture, Vector4.One));
        if (!_hasFace)
        {
            string initial = StringInfo.GetNextTextElement(name).ToUpperInvariant();
            art.Add(Text("HomeAvatarInitial", face, initial, 38 * s, Ink, "Center", stamp: true));
        }

        float left = face.X + side + 14 * s;
        string note = plays.Length > 0 && plays != name ? Loc.Tr("Player: {1}", Short(plays)) : _steam is null ? "" : "Steam";
        var text = new UiRect(left, frame.Y + (note.Length > 0 ? 18 : 29) * s, frame.X + frame.Width - 22 * s - left, 32 * s);
        art.Add(Text("HomeProfileName", text, name, 28 * s, Ink, stamp: true));
        art.Add(Text("HomeProfileNote", text with { Y = text.Y + 32 * s, Height = 20 * s }, note, 15 * s, Ink));
    }

    /// <summary>
    /// <paramref name="name"/> cut to what the frame has room for.
    /// </summary>
    static string Short(string name) => name.Length > 20 ? name[..19] + "…" : name;

    /// <summary>
    /// The plate that enters the server, with the line to its mark on the map.
    /// </summary>
    void DrawPlate(List<UiControl> art)
    {
        float s = Scale;
        var plate = Plate();
        if (Mark() is { } mark) DrawLead(art, mark, plate);

        float blur = 2 * MathF.Ceiling(ShadowBlur * s);
        art.Add(Picture("HomePlateShadow", new(plate.X - blur, plate.Y + 10 * s - blur, plate.Width + 2 * blur, plate.Height + 2 * blur), ShadowPicture,
            new(1, 1, 1, 0.45f)));

        float hover = player.TitleMenu.TitleHover("HomePlate", plate.Contains(player.Mouse.X, player.Mouse.Y));
        art.Add(Fill("HomePlate", plate, Vector4.Lerp(Dark, Rust, hover)));

        var (title, note) = PlateText();
        var text = new UiRect(plate.X + 24 * s, plate.Y + 15 * s, plate.Width - 48 * s, 42 * s);
        art.Add(Text("HomePlateTitle", text, title, 36 * s, Light, stamp: true));
        art.Add(Text("HomePlateNote", text with { Y = text.Y + 44 * s, Height = 22 * s }, note, 16 * s, Vector4.Lerp(Pale, Light, hover)));
    }

    /// <summary>
    /// The ring round <paramref name="mark"/> and the line from it to <paramref name="plate"/>.
    /// </summary>
    void DrawLead(List<UiControl> art, Vector2 mark, UiRect plate)
    {
        float s = Scale;
        var to = mark.X < plate.X ? new Vector2(plate.X, plate.Y + plate.Height / 2)
            : new Vector2(mark.X, mark.Y < plate.Y ? plate.Y : plate.Y + plate.Height);
        var way = Vector2.Normalize(to - mark);
        var from = mark + way * 17 * s;
        var middle = (from + to) / 2;
        float length = Vector2.Distance(from, to), thick = 5 * s;
        art.Add(Picture("HomeLead", new(middle.X - length / 2, middle.Y - thick / 2, length, thick), LinePicture, Dark, angle: MathF.Atan2(way.Y, way.X)));

        float ring = MathF.Ceiling(40 * s);
        art.Add(Picture("HomeRing", new(mark.X - ring / 2, mark.Y - ring / 2, ring, ring), RingPicture, Hex(0xa33a20)));
        if (Home.LastVisit is not null) art.Add(Picture("HomeRingDot", new(mark.X - 6 * s, mark.Y - 6 * s, 12 * s, 12 * s), RingPicture, Dark));
    }

    /// <summary>
    /// The column at the left; a line moves aside under the mouse.
    /// </summary>
    void DrawColumn(List<UiControl> art)
    {
        float s = Scale;
        foreach (var (widget, caption, at) in PlacedColumn())
        {
            float hover = player.TitleMenu.TitleHover(widget, at.Contains(player.Mouse.X, player.Mouse.Y));
            art.Add(Text("HomeColumn:" + widget, at with { X = at.X + 8 * hover * s }, caption, ColumnText * s, Vector4.Lerp(Ink, Rust, hover), stamp: true));
        }
    }

    /// <summary>
    /// A line of text on the map, over a pale halo.
    /// </summary>
    void DrawOnMap(List<UiControl> art, string name, UiRect at, string text, float pixels, Vector4 colour, string align, bool stamp = false)
    {
        float reach = HaloReach * Scale;
        foreach (var (x, y) in ((int, int)[])[(-1, -1), (1, -1), (-1, 1), (1, 1), (0, -1), (0, 1), (-1, 0), (1, 0)])
            art.Add(Text(name + "Halo" + x + y, at with { X = at.X + x * reach, Y = at.Y + y * reach }, text, pixels, Halo, align, stamp));

        art.Add(Text(name, at, text, pixels, colour, align, stamp));
    }

    /// <summary>
    /// A filled rectangle.
    /// </summary>
    static UiControl Fill(string name, UiRect at, Vector4 colour) =>
        new(name, "Panel", at, "", "", "", true, new Dictionary<string, string>(), colour, Pickable: false);

    /// <summary>
    /// The picture <paramref name="texture"/>, or a <paramref name="part"/> of it in fractions, tinted and turned about its middle.
    /// </summary>
    static UiControl Picture(string name, UiRect at, string texture, Vector4 tint, float angle = 0, UiRect? part = null)
    {
        var properties = new Dictionary<string, string>
        {
            ["ImageTexture"] = texture,
            ["Colour"] = FormattableString.Invariant($"{tint.X} {tint.Y} {tint.Z} {tint.W}"),
        };
        if (angle != 0) properties["ImageAngle"] = angle.ToString(CultureInfo.InvariantCulture);
        if (part is { } p) properties["ImageUv"] = FormattableString.Invariant($"{p.X} {p.Y} {p.Width} {p.Height}");
        return new(name, "ImageBox", at, "", "", "", true, properties, Vector4.Zero, Pickable: false);
    }

    /// <summary>
    /// One line of text <paramref name="pixels"/> tall, in the game's stamp face with <paramref name="stamp"/>; text too long for its place is smaller.
    /// </summary>
    UiControl Text(string name, UiRect at, string text, float pixels, Vector4 colour, string align = "Left VCenter", bool stamp = false)
    {
        var properties = new Dictionary<string, string> { ["TextAlign"] = align };
        if (stamp)
        {
            float width = player.MeasureBannerText(text, pixels);
            if (width > at.Width) pixels *= at.Width / width;
            properties["FontName"] = MeitouUiRenderer.BannerFont;
            properties[MeitouControlPainter.PlainBannerProperty] = "true";
        }

        if (!stamp || player.NativeMeitouHud)
            properties["FontPixels"] = Math.Max(11, (int)MathF.Round(pixels)).ToString(CultureInfo.InvariantCulture);
        return new(name, "TextBox", at, text, "", "", true, properties, Vector4.Zero, colour, Pickable: false, TextScale: player.BannerScale(pixels));
    }

    #endregion

    #region Texts

    /// <summary>
    /// The server's state in a line.
    /// </summary>
    string State() => Home switch
    {
        { Updates: { Stage: UpdateStage.Downloading } update } => Loc.Tr("Downloading version {1}", update.Version),
        { Updates: { Stage: UpdateStage.Ready } update } => Loc.Tr("Version {1} is ready", update.Version),
        { State: HomeState.Asking } => Loc.Tr("Looking for the server…"),
        { State: HomeState.Online, Info: { MaxPlayers: <= 0 } info } => Loc.Tr("Online, players: {1}", info.Players),
        { State: HomeState.Online, Info: { } info } => Loc.Tr("Online, {1} of {2} players", info.Players, info.MaxPlayers),
        { State: HomeState.Full, Info: { } info } => Loc.Tr("Full, {1} of {2} players", info.Players, info.MaxPlayers),
        { State: HomeState.OtherVersion } => Loc.Tr("The server runs another version"),
        _ => Loc.Tr("Server offline"),
    };

    /// <summary>
    /// The plate's title and the line under it.
    /// </summary>
    (string Title, string Note) PlateText()
    {
        if (Home.Joining) return (Loc.Tr("Connecting…"), Loc.Tr("Click to cancel"));
        if (Home.Updates is { Stage: UpdateStage.Downloading } coming) return (Loc.Tr("Updating KenshiMO"), Loc.Tr("{1}% downloaded", coming.Percent));
        if (Home.Updates is { Stage: UpdateStage.Ready } here) return (Loc.Tr("Update KenshiMO"), Loc.Tr("Click to restart with version {1}", here.Version));

        return Home.State switch
        {
            HomeState.Offline => (Loc.Tr("Try again"), Loc.Tr("Server offline")),
            HomeState.OtherVersion => (EnterText(), Loc.Tr("Update the game to play")),
            HomeState.Full => (Loc.Tr("Join the queue"), WhoText()),
            _ => (EnterText(), WhoText()),
        };
    }

    /// <summary>
    /// Where the plate leads, in words: a town by its name only when the player left off in it.
    /// </summary>
    string EnterText() => Home.LastVisit switch
    {
        null => Loc.Tr("Start in {1}", Home.StartTown?.Name ?? "KenshiMO"),
        { Outside: false, Place: { Length: > 0 } town } => Loc.Tr("Back to {1}", town),
        _ => Loc.Tr("Continue"),
    };

    /// <summary>
    /// Where the player goes back to when it is no town, else who; or what a new player can do.
    /// </summary>
    string WhoText() => Home.LastVisit switch
    {
        null => Loc.Tr("Choose another town on the map"),
        { Outside: true, Place: { Length: > 0 } region } => Loc.Tr("Out in the open: {1}", region),
        { Squad: > 1 } visit => Loc.Tr("{1} and {2} more", visit.Character, visit.Squad - 1),
        var visit => visit.Character,
    };

    /// <summary>
    /// The lines the credits open with: this game and the one it is made from, as its licence asks.
    /// </summary>
    internal static string Credits() => string.Join('\n',
        "KenshiMO",
        Loc.Tr("A modified version of MeitouClient, by VlcekM and contributors"),
        "github.com/VlcekM/MeitouClient",
        Loc.Tr("Free software under the {1} licence", "GPL-3.0-or-later"),
        Loc.Tr("Not affiliated with Lo-Fi Games, the makers of Kenshi"),
        "", "");

    #endregion
}
