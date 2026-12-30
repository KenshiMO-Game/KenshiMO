using System.Numerics;
using Meitou.Data.Textures;
using Meitou.Data.Ui;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Ui;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// The way to the title: someone walks the roads of the title's map from town to town and leaves footprints in the sand. The view stands still on one
/// road at a time, since the start holds the frames often: a pause is then the walker's, not the picture's. Once the title is ready and the frames come
/// evenly the view draws back to the title's own, where every footprint lies on a dash of its roads.
/// </summary>
sealed class LoadingWalk : IDisposable
{
    #region Showing

    /// <summary>
    /// The nearest the view gets, and the room it leaves round a road, in units of the 1600x900 frame.
    /// </summary>
    const float Nearest = 2.6f, RoomAcross = 700, RoomDown = 270;

    /// <summary>
    /// Seconds the view takes to pass to the next road, to draw back at the end, and the sand to show.
    /// </summary>
    const float PassSeconds = 0.35f, BackSeconds = 1.0f, SandSeconds = 0.3f;

    /// <summary>
    /// How far the walker goes on, in the same units, while a town's name shows.
    /// </summary>
    const float TownSteps = 14;

    /// <summary>
    /// Where the walk begins when a game was left: the load is short and the start's was seen.
    /// </summary>
    const float ReturnFrom = 0.86f;

    /// <summary>
    /// The colours: the inks of a footprint in the sand and of a road, the light on a footprint's edge, and the towns' ink.
    /// </summary>
    static readonly Vector3 Print = new(0.29f, 0.165f, 0.10f), Road = new(0.478f, 0.141f, 0.075f), Light = new(0.95f, 0.91f, 0.80f);

    /// <inheritdoc cref="Print"/>
    static readonly Vector4 Ink = new(0.106f, 0.063f, 0.047f, 1);

    /// <summary>
    /// Draws it all.
    /// </summary>
    readonly MeitouUiRenderer _renderer;

    /// <summary>
    /// Finds the game's files.
    /// </summary>
    readonly Func<string, string?> _resolve;

    /// <summary>
    /// The way walked.
    /// </summary>
    readonly WalkRoute _route;

    /// <summary>
    /// The footprint and the bare paper at the left.
    /// </summary>
    readonly (GpuTexture Texture, SampledTexture Sampled) _foot, _veil;

    /// <summary>
    /// The walker's pace. A held frame counts up to a quarter of a second: a few steps show at once instead of the walk standing still.
    /// </summary>
    readonly LoadingPace _pace;

    /// <summary>
    /// The sand being printed on a worker and the part of the map it shows; then on the GPU, with how much of it shows.
    /// </summary>
    (Task<RgbaImage> Print, UiRect Area)? _printing;

    /// <inheritdoc cref="_printing"/>
    (GpuTexture Texture, SampledTexture Sampled, UiRect Area)? _sand;

    /// <summary>
    /// How much of the sand shows, how far the view is on its way to the road it shows, and how far it has drawn back, each 0..1.
    /// </summary>
    float _seen, _passed, _back;

    /// <summary>
    /// The road the view shows and the one before.
    /// </summary>
    int _leg, _legBefore;

    /// <summary>
    /// The walk over the roads of <paramref name="home"/>, drawn with <paramref name="renderer"/>.
    /// </summary>
    internal LoadingWalk(MeitouUiRenderer renderer, Func<string, string?> resolve, HomeFile home)
    {
        (_renderer, _resolve, _route) = (renderer, resolve, new(home));
        _pace = new(home.Loading?.WalkSeconds ?? 0, longestStep: 0.25);
        _foot = renderer.CreateRgbaTexture(MapTitleArt.Foot(), "kenshimo footprint", mipmaps: true);
        _veil = renderer.CreateRgbaTexture(MapTitleArt.Veil(), "kenshimo veil");
        Restart(returning: false);
    }

    /// <summary>
    /// The view is the title's: what is left is to let it through.
    /// </summary>
    internal bool Arrived => _back >= 1;

    /// <summary>
    /// The player wants no more of it.
    /// </summary>
    internal void Hurry() => _pace.Hurried = true;

    /// <summary>
    /// Starts the walk again, near its end when <paramref name="returning"/> from a game.
    /// </summary>
    internal void Restart(bool returning)
    {
        _pace.Restart(returning ? ReturnFrom : 0);
        (_seen, _passed, _back) = (0, 1, 0);
        _leg = _legBefore = LegAt(_pace.Done * _route.Length);
    }

    /// <summary>
    /// Lets the sand go; the next showing prints it again.
    /// </summary>
    internal void Release()
    {
        _sand?.Texture.Dispose();
        (_sand, _printing) = (null, null);
    }

    /// <summary>
    /// Has the sand printed for a window of <paramref name="across"/> by <paramref name="down"/> units, and takes it once it is.
    /// </summary>
    void TakeSand(float across, float down)
    {
        if (_sand is not null) return;

        if (_printing is null)
        {
            if (_resolve("GUI_Map.dds") is not { } file) return;

            var corner = new Vector2(MapTitleArt.FrameLeft, MapTitleArt.FrameTop - (down - 900) / 2 * MapTitleArt.Zoom);
            var size = new Vector2(across, down) * MapTitleArt.Zoom;
            var area = new UiRect(MathF.Floor(corner.X), MathF.Floor(corner.Y), MathF.Ceiling(size.X), MathF.Ceiling(size.Y));
            _printing = (Task.Run(() => MapTitleArt.Sand(file, area)), area);
            return;
        }

        if (_printing is not { Print: { IsCompletedSuccessfully: true } print, Area: var printed }) return;

        var (texture, sampled) = _renderer.CreateRgbaTexture(print.Result, "kenshimo sand", mipmaps: true);
        (_sand, _printing) = ((texture, sampled, printed), null);
    }

    /// <summary>
    /// Releases what it holds on the GPU.
    /// </summary>
    public void Dispose()
    {
        Release();
        _foot.Texture.Dispose();
        _veil.Texture.Dispose();
    }

    #endregion

    #region Moving

    /// <summary>
    /// The road at a place along the walk.
    /// </summary>
    int LegAt(float along)
    {
        int leg = _route.Legs.FindIndex(l => along < l.End);
        return leg < 0 ? _route.Legs.Count - 1 : leg;
    }

    /// <summary>
    /// Moves the walker on for a load at <paramref name="progress"/>, the view with it, and once the load is <paramref name="over"/> and the walk ends,
    /// the view back.
    /// </summary>
    void Move(float progress, bool over)
    {
        _pace.Frame(over ? 1 : 0.7f + 0.27f * progress);
        float step = (float)_pace.Step * (_pace.Hurried ? 3 : 1);
        if (_sand is not null) _seen = Math.Min(1, _seen + step / SandSeconds);

        _passed = Math.Min(1, _passed + step / PassSeconds);
        int leg = LegAt(_pace.Done * _route.Length - 0.5f);
        if (leg != _leg && _passed >= 1) (_legBefore, _leg, _passed) = (_leg, leg, 0);

        if (over && _pace.Done >= 1 && _passed >= 1 && (_back > 0 || _pace.Steady || _pace.Hurried))
            _back = Math.Min(1, _back + Math.Min(step, 0.034f) / BackSeconds);
    }

    /// <summary>
    /// What the window shows: the zoom and the place of the frame in its middle.
    /// </summary>
    readonly record struct View(float Zoom, Vector2 Middle);

    /// <summary>
    /// The view of a road, inside the title's view of <paramref name="across"/> by <paramref name="down"/> units.
    /// </summary>
    View Of(int leg, float across, float down)
    {
        if (leg < 0) return new(1, new(across / 2, 450));

        var box = _route.Legs[leg].Box;
        float zoom = Math.Clamp(Math.Min((across - RoomAcross) / Math.Max(box.Width, 1), (down - RoomDown) / Math.Max(box.Height, 1)), 1, Nearest);
        var half = new Vector2(across, down) / (2 * zoom);
        var middle = new Vector2(box.X + box.Width / 2 - 90 / zoom, box.Y + box.Height / 2 - 20 / zoom);
        return new(zoom, new(Math.Clamp(middle.X, half.X, across - half.X), Math.Clamp(middle.Y, 450 - down / 2 + half.Y, 450 + down / 2 - half.Y)));
    }

    /// <summary>
    /// <paramref name="near"/> on its way to the title's view, <paramref name="back"/> (0..1) of it done.
    /// </summary>
    static View Back(View near, float back, float across)
    {
        if (near.Zoom <= 1.001f) return new(1, new(across / 2, 450));

        float zoom = MathF.Pow(near.Zoom, 1 - Ease(back));
        float done = (1 / zoom - 1 / near.Zoom) / (1 - 1 / near.Zoom);
        return new(zoom, Vector2.Lerp(near.Middle, new(across / 2, 450), done));
    }

    /// <summary>
    /// Smoothstep of <paramref name="t"/>.
    /// </summary>
    static float Ease(float t)
    {
        t = Math.Clamp(t, 0, 1);
        return t * t * (3 - 2 * t);
    }

    #endregion

    #region Drawing

    /// <summary>
    /// One frame over the whole window, in the frame <see cref="_renderer"/> has begun; <paramref name="s"/> is how many pixels a unit takes.
    /// </summary>
    internal void Draw(int width, int height, float s, float progress, bool over)
    {
        float across = width / s, down = height / s;
        TakeSand(across, down);
        Move(progress, over);

        _renderer.Rect(new(0, 0, width, height), new(MapTitleArt.Bare, 1));
        var view = Back(Of(_leg, across, down), _back, across);
        if (_passed < 1) DrawView(Of(_legBefore, across, down), width, height, s);

        _renderer.PushOpacity(Ease(_passed));
        DrawView(view, width, height, s);
        _renderer.PopOpacity();
        _renderer.Texture(_veil.Sampled, new(0, 0, 1600 * s, height), new(0, 0, 1, 1), Vector4.One);
    }

    /// <summary>
    /// The sand, the footprints so far and the towns passed, as <paramref name="view"/> shows them.
    /// </summary>
    void DrawView(View view, int width, int height, float s)
    {
        var half = new Vector2(width, height) / (2 * s * view.Zoom);
        Vector2 OnScreen(Vector2 at) => (at - view.Middle + half) * (view.Zoom * s);

        if (_sand is { } sand)
        {
            var corner = (view.Middle - half - MapTitleArt.OnFrame(new(sand.Area.X, sand.Area.Y))) * MapTitleArt.Zoom;
            var end = corner + half * 2 * MapTitleArt.Zoom;
            var part = new Vector4(corner.X / sand.Area.Width, corner.Y / sand.Area.Height, end.X / sand.Area.Width, end.Y / sand.Area.Height);
            _renderer.Texture(sand.Sampled, new(0, 0, width, height), part, new(1, 1, 1, _seen));
        }

        float walked = _pace.Done * (_route.Length + TownSteps), near = Math.Clamp((view.Zoom - 1) / (Nearest - 1), 0, 1);
        foreach (var print in _route.Prints)
        {
            if (print.Along > walked) break;

            DrawPrint(print, OnScreen(print.At), view.Zoom * s, walked - print.Along, near);
        }

        foreach (var (town, at, along) in _route.Towns)
            if (walked >= along) DrawTown(town, OnScreen(at), s * (1 + (view.Zoom - 1) * 0.55f), Ease((walked - along) / TownSteps));
    }

    /// <summary>
    /// A footprint the walker is <paramref name="behind"/> units past. Seen from <paramref name="near"/> (0..1) it is one of a pair in the sand; from the
    /// title's view it lies on the road's line, in its ink.
    /// </summary>
    void DrawPrint(Footprint print, Vector2 at, float scale, float behind, float near)
    {
        float worn = 1 - 0.45f * near * Ease((behind - 200) / 350), alpha = Ease(behind / 8) * worn;
        var (sin, cos) = MathF.SinCos(print.Angle);
        at += new Vector2(-sin, cos) * (print.Side * float.Lerp(0.6f, 4.1f, near) * scale);
        float angle = print.Angle + print.Side * 0.12f * near;
        var size = new Vector2(MapTitleArt.FootLength, MapTitleArt.FootWidth * float.Lerp(0.8f, 1, near)) * scale;
        void Put(Vector2 middle, Vector4 colour) => _renderer.RotatedTexture(_foot.Sampled,
            new(middle.X - size.X / 2, middle.Y - size.Y / 2, size.X, size.Y), new(0, 0, 1, 1), angle, colour, flipV: print.Side < 0);

        if (near > 0.05f) Put(at + new Vector2(0.45f, 0.7f) * scale, new(Light, 0.6f * near * alpha));
        Put(at, new(Vector3.Lerp(Road, Print, near), alpha));
    }

    /// <summary>
    /// A town's mark and name, set as the title sets them, at <paramref name="s"/> of their size there.
    /// </summary>
    void DrawTown(HomeTown town, Vector2 at, float s, float seen)
    {
        const float text = 27, gap = 18, keep = 8;   // keep: what DrawBannerText leaves free at each side of its box
        float radius = MapTitleArt.MarkRadius / MapTitleArt.Zoom * s * (2 - seen);
        var ink = Ink with { W = seen };
        _renderer.Rect(new(at.X - radius, at.Y - radius, 2 * radius, 2 * radius), ink, radius);

        float width = _renderer.MeasureBannerText(town.Name, text * s, uppercase: false);
        float left = town.NoteLeft ? at.X - gap * s - width : at.X + gap * s, top = at.Y - (24 + (town.NoteUp ? 42 : 0)) * s;
        _renderer.DrawBannerText(town.Name, new(left - keep, top, width + 2 * keep + 1, 28 * s), text * s, ink, shadow: false, uppercase: false);
    }

    #endregion
}
