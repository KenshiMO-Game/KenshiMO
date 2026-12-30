using System.Numerics;
using Meitou.Data.Ui;
using Meitou.Game.Rendering.Gpu;
using Meitou.Game.Rendering.Ui;
using Meitou.Game.Title;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// Where a load leads, as the loading screen says it.
/// </summary>
/// <param name="Line">The small line over the place.</param>
/// <param name="Place">The place's name, asked each frame until it is known.</param>
/// <param name="Home">The load is the home server's: the tips are KenshiMO's, not Kenshi's.</param>
sealed record LoadingGoal(string Line, Func<string?> Place, bool Home = false)
{
    /// <summary>
    /// The title, which is no place in the world: its load shows the walk over its map (<see cref="LoadingWalk"/>).
    /// </summary>
    internal static readonly LoadingGoal Title = new("", () => null);
}

/// <summary>
/// KenshiMO's loading screen (the Meitou interface's): on the ways into the world a sheet of paper on which one of the game's pictures draws itself
/// (<see cref="SketchPass"/>), over where the player goes, a tip and the running step; on the way to the title the walk over its map
/// (<see cref="LoadingWalk"/>). Both keep a pace of their own (<see cref="LoadingPace"/>) and, on a quick load, end after it. Sizes are those of a
/// 1600x900 frame.
/// </summary>
sealed class LoadingSheet : IDisposable
{
    #region Showing

    /// <summary>
    /// The texts' ink.
    /// </summary>
    static readonly Vector4 Ink = new(0.106f, 0.063f, 0.047f, 1);

    /// <summary>
    /// Draws the texts and the wordmark.
    /// </summary>
    readonly MeitouUiRenderer _renderer;

    /// <summary>
    /// Paints the paper and the drawing.
    /// </summary>
    readonly SketchPass _pass;

    /// <summary>
    /// The drawings.
    /// </summary>
    readonly SketchShelf _shelf;

    /// <summary>
    /// The way to the title.
    /// </summary>
    readonly LoadingWalk _walk;

    /// <summary>
    /// KenshiMO's tips (<see cref="HomeFile.Tips"/>).
    /// </summary>
    readonly HomeTip[] _tips;

    /// <summary>
    /// The finished drawing stays this long, a hurried one this long, and at most this long while the interface is made behind it.
    /// </summary>
    const double StillSeconds = 0.35, HurriedStill = 0.05, LongestStill = 1.5;

    /// <summary>
    /// The wordmark and its height for a width of 1; null when it is missing.
    /// </summary>
    readonly (GpuTexture Texture, SampledTexture Sampled, float Height)? _wordmark;

    /// <summary>
    /// The drawing being read on a worker.
    /// </summary>
    Task<Sketch?>? _reading;

    /// <summary>
    /// This showing's drawing could not be read: the paper stays bare.
    /// </summary>
    bool _unread;

    /// <summary>
    /// The drawing's pace.
    /// </summary>
    readonly LoadingPace _pace;

    /// <summary>
    /// The hand has begun: it waits for the even frames, as the world's first ones take up to a second each.
    /// </summary>
    bool _begun;

    /// <summary>
    /// Seconds the finished drawing has stayed.
    /// </summary>
    double _still;

    /// <summary>
    /// This showing's tip of <see cref="_tips"/>; null without any.
    /// </summary>
    HomeTip? _tip;

    /// <summary>
    /// The place's name once <see cref="Goal"/> knows it.
    /// </summary>
    string? _place;

    /// <summary>
    /// Where the load leads; null says nothing of it.
    /// </summary>
    internal LoadingGoal? Goal
    {
        get;
        set => (field, _place) = (value, null);
    }

    /// <summary>
    /// The load leads into the world, not to the title.
    /// </summary>
    bool ToWorld => Goal != LoadingGoal.Title;

    /// <summary>
    /// Whether the picture is at its end, for what is behind to show.
    /// </summary>
    internal bool Settled => ToWorld
        ? !Drawing && _still >= (_pace.Hurried ? HurriedStill : StillSeconds) && (_pace.Steady || _still >= LongestStill)
        : _walk.Arrived;

    /// <summary>
    /// Whether the interface may be made behind the sheet, which holds a frame or two: not while the hand draws. The walk only seems to pause.
    /// </summary>
    internal bool AllowsInterface => !ToWorld || !Drawing;

    /// <summary>
    /// There is a drawing, or one being read, that is not finished.
    /// </summary>
    bool Drawing => (_pass.HasSketch || _reading is not null) && _pace.Done < 1;

    /// <summary>
    /// The start's sheet, which leads to the title, drawing with <paramref name="renderer"/> the pictures <paramref name="resolve"/> finds.
    /// </summary>
    internal LoadingSheet(IGpuContext gpu, MeitouUiRenderer renderer, Func<string, string?> resolve)
    {
        var home = HomeFile.Load();
        (_renderer, _pass, _shelf, _walk) = (renderer, new(gpu), new(resolve), new(renderer, resolve, home));
        (_tips, _pace) = (home.Tips ?? [], new(home.Loading?.DrawSeconds ?? 0, longestStep: 1 / 30.0));
        if (TitleLogo.Load("kenshimo-wordmark.png") is { } image)
        {
            var (texture, sampled) = renderer.CreateRgbaTexture(image, "kenshimo wordmark", mipmaps: true);
            _wordmark = (texture, sampled, image.Height / (float)image.Width);
        }

        Goal = LoadingGoal.Title;
        PickTip();
    }

    /// <summary>
    /// Starts a new showing: another drawing from nothing, another tip.
    /// </summary>
    internal void Restart()
    {
        Release();
        _walk.Restart(returning: true);
        PickTip();
    }

    /// <summary>
    /// The player wants no more of the picture: it ends in a moment.
    /// </summary>
    internal void Hurry()
    {
        (_pace.Hurried, _begun) = (true, true);
        _walk.Hurry();
    }

    /// <summary>
    /// Takes the next of KenshiMO's tips for this showing; the first of a run is any of them.
    /// </summary>
    void PickTip()
    {
        if (_tips.Length == 0) return;

        int last = _tip is null ? Random.Shared.Next(_tips.Length) : Array.IndexOf(_tips, _tip);
        _tip = _tips[(last + 1) % _tips.Length];
    }

    /// <summary>
    /// Lets the drawing go; the next showing reads another.
    /// </summary>
    internal void Release()
    {
        _pass.SetSketch(null, _renderer);
        _pace.Restart();
        _walk.Release();
        (_reading, _unread, _begun, _still) = (null, false, false, 0);
    }

    /// <summary>
    /// Asks for a drawing while there is none, and puts it on the GPU once it is read.
    /// </summary>
    void TakeSketch()
    {
        if (_pass.HasSketch || _unread) return;

        if (_reading is null)
        {
            if (_shelf.Next() is { } file) _reading = Task.Run(() => _shelf.Read(file));
            return;
        }

        if (!_reading.IsCompleted) return;

        _unread = _reading.Result is null;
        _pass.SetSketch(_reading.Result, _renderer);
        _reading = null;
    }

    /// <summary>
    /// Moves the drawing on for a load at <paramref name="progress"/>, <paramref name="over"/> or not.
    /// </summary>
    void Move(float progress, bool over)
    {
        bool drawing = Drawing;
        _pace.Frame(over ? 1 : 0.25f + 0.7f * progress, held: !_begun);
        _begun |= _pass.HasSketch && _pace.Steady;
        if (drawing && !Drawing) _pace.Settle();   // the interface is made behind it from now on

        _still = over && !Drawing ? _still + _pace.Step : 0;
    }

    /// <summary>
    /// Releases what it holds on the GPU.
    /// </summary>
    public void Dispose()
    {
        _pass.Dispose();
        _walk.Dispose();
        _wordmark?.Texture.Dispose();
    }

    #endregion

    #region Drawing

    /// <summary>
    /// One frame over all of <paramref name="target"/>: the load at <paramref name="progress"/> (0..1) in the step <paramref name="step"/>, or
    /// <paramref name="over"/>, with <paramref name="kenshiTip"/> on a load that is not <see cref="LoadingGoal.Home"/>.
    /// </summary>
    internal void Draw(GpuTexture target, int width, int height, float progress, bool over, string step, string kenshiTip, float opacity)
    {
        float s = MathF.Min(width / 1600f, height / 900f);
        if (!ToWorld)
        {
            DrawWalk(target, width, height, s, progress, over, step, opacity);
            return;
        }

        TakeSketch();
        Move(progress, over);
        float across = SketchField.Width * s, down = SketchField.Height * s;
        var place = new UiRect((width - across) / 2, (height - down) / 2 - 26 * s, across, down);
        _pass.Draw(target, width, height, place, s, _pace.Done, opacity);

        _renderer.BeginFrame(width, height);
        _renderer.PushOpacity(opacity);
        DrawGoal(height, s);
        DrawTip(height, s, kenshiTip);
        DrawProgress(width, height, s, over && Drawing && !_pace.Hurried ? Loc.Tr("Ready. Click to go in") : ProgressText(progress, step));
        _renderer.Flush(target);
    }

    /// <summary>
    /// One frame of the way to the title, its wordmark and line where the title has its own.
    /// </summary>
    void DrawWalk(GpuTexture target, int width, int height, float s, float progress, bool over, string step, float opacity)
    {
        _renderer.BeginFrame(width, height);
        _renderer.PushOpacity(opacity);
        _walk.Draw(width, height, s, progress, over);
        if (_wordmark is { } mark) _renderer.Texture(mark.Sampled, new(64 * s, 64 * s, 430 * s, 430 * s * mark.Height), new(0, 0, 1, 1), Vector4.One);

        float line = 19 * s;
        _renderer.DrawText(ProgressText(progress, step), 68 * s, 197 * s - _renderer.LineHeight(line) / 2, line, Ink);
        _renderer.Flush(target);
    }

    /// <summary>
    /// How far the load is and its running step.
    /// </summary>
    static string ProgressText(float progress, string step)
    {
        int percent = (int)Math.Clamp(MathF.Round(progress * 100), 0, 100);
        return percent == 100 || step.Length == 0 ? Loc.Tr("Ready") : Loc.Tr("{1}%, preparing: {2}", percent, Loc.Tr(step));
    }

    /// <summary>
    /// Where the load leads, at the left.
    /// </summary>
    void DrawGoal(int height, float s)
    {
        if (Goal is not { } goal) return;

        _place ??= goal.Place() is { Length: > 0 } known ? known : null;
        if (_place is null) return;

        float left = 76 * s, top = DrawStamp(_place, left, height - 54 * s, 484 * s, 84 * s), line = 21 * s;
        _renderer.DrawText(goal.Line, left, top - 8 * s - _renderer.LineHeight(line), line, Ink);
    }

    /// <summary>
    /// The tip, in the middle; a longer one grows upwards.
    /// </summary>
    void DrawTip(int height, float s, string kenshiTip)
    {
        var (title, text) = Goal is { Home: true } && _tip is { } own ? (Loc.Tr(own.Title), Loc.Tr(own.Text)) : (Loc.Tr("Tip"), kenshiTip);
        if (text.Length == 0) return;

        float left = 600 * s, size = 20 * s, pitch = 28.4f * s;
        var lines = _renderer.WrapText(text.Replace("\\n", "\n", StringComparison.Ordinal), 590 * s, size);
        float top = height - 56 * s - lines.Count * pitch;
        for (int i = 0; i < lines.Count; i++) _renderer.DrawText(lines[i], left, top + i * pitch, size, Ink);

        DrawStamp(title, left, top - 7 * s, 590 * s, 29 * s);
    }

    /// <summary>
    /// The wordmark over <paramref name="text"/>, at the right; a long one goes on below.
    /// </summary>
    void DrawProgress(int width, int height, float s, string text)
    {
        float right = width - 70 * s, room = 330 * s, size = 19 * s;
        float top = height - 56 * s - _renderer.LineHeight(size), pitch = 23 * s;
        var lines = _renderer.WrapText(text, room, size);
        for (int i = 0; i < lines.Count; i++)
            _renderer.DrawText(lines[i], right - _renderer.MeasureText(lines[i], size), top + i * pitch, size, Ink);

        if (_wordmark is not { } mark) return;

        float across = 270 * s, tall = across * mark.Height;
        _renderer.Texture(mark.Sampled, new(right - across, top - 16 * s - tall, across, tall), new(0, 0, 1, 1), Vector4.One);
    }

    /// <summary>
    /// A line in the game's stamp face that ends at <paramref name="bottom"/>, smaller when it does not fit in <paramref name="room"/>; returns its top.
    /// </summary>
    float DrawStamp(string text, float left, float bottom, float room, float size)
    {
        const float fit = 8;   // what DrawBannerText keeps free at each side of its box
        float width = _renderer.MeasureBannerText(text, size, uppercase: false);
        if (width > room)
        {
            size *= room / width;
            width = _renderer.MeasureBannerText(text, size, uppercase: false);
        }

        float tall = size * 0.95f;
        _renderer.DrawBannerText(text, new(left - fit, bottom - tall, width + 2 * fit + 1, tall), size, Ink, shadow: false, uppercase: false);
        return bottom - tall;
    }

    #endregion
}
