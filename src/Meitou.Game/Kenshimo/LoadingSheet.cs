using System.Diagnostics;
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
    /// The title, which is no place in the world: its load shows the bare paper with the wordmark and how far it is.
    /// </summary>
    internal static readonly LoadingGoal Title = new("", () => null);
}

/// <summary>
/// KenshiMO's loading screen (the Meitou interface's): a sheet of paper on which one of the game's pictures draws itself as far as the load is
/// (<see cref="SketchPass"/>), over where the player goes, a tip and the running step. The drawings are for the ways into the world only
/// (<see cref="LoadingGoal.Title"/>). Sizes are those of a 1600x900 frame.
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
    /// KenshiMO's tips (<see cref="HomeFile.Tips"/>).
    /// </summary>
    readonly HomeTip[] _tips = HomeFile.Load().Tips ?? [];

    /// <summary>
    /// How fast the drawing follows the load, and at its end, a second.
    /// </summary>
    const float Pace = 6, LastPace = 9;

    /// <summary>
    /// The wordmark and its height for a width of 1; null when it is missing.
    /// </summary>
    readonly (GpuTexture Texture, SampledTexture Sampled, float Height)? _wordmark;

    /// <summary>
    /// The drawing being read on a worker.
    /// </summary>
    Task<Sketch?>? _reading;

    /// <summary>
    /// How much of the drawing shows done: it follows the load's progress, which jumps, smoothly.
    /// </summary>
    float _done;

    /// <summary>
    /// When the last frame was painted (a <see cref="Stopwatch"/> timestamp); 0 before the first of a showing.
    /// </summary>
    long _last;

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
    /// How long the sheet stays once the load is done, for the last strokes to be seen; nothing without a drawing.
    /// </summary>
    internal double FinishSeconds => _pass.HasSketch ? 0.6 : 0;

    /// <summary>
    /// The start's sheet, which leads to the title, drawing with <paramref name="renderer"/> the pictures <paramref name="resolve"/> finds.
    /// </summary>
    internal LoadingSheet(IGpuContext gpu, MeitouUiRenderer renderer, Func<string, string?> resolve)
    {
        (_renderer, _pass, _shelf) = (renderer, new(gpu), new(resolve));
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
        PickTip();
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
        (_reading, _done, _last) = (null, 0, 0);
    }

    /// <summary>
    /// Asks for a drawing while there is none, and puts it on the GPU once it is read.
    /// </summary>
    void TakeSketch()
    {
        if (_pass.HasSketch) return;

        if (_reading is null)
        {
            if (_shelf.Next() is { } file) _reading = Task.Run(() => _shelf.Read(file));
            return;
        }

        if (!_reading.IsCompleted) return;

        _pass.SetSketch(_reading.Result, _renderer);
        _reading = null;
    }

    /// <summary>
    /// Brings the drawing nearer to <paramref name="progress"/>.
    /// </summary>
    void Follow(float progress)
    {
        long now = Stopwatch.GetTimestamp();
        float seconds = _last == 0 ? 0 : (float)Math.Min(Stopwatch.GetElapsedTime(_last, now).TotalSeconds, 0.1);
        _last = now;
        if (_pass.HasSketch) _done += (progress - _done) * Math.Min(1, seconds * (progress < 1 ? Pace : LastPace));
    }

    /// <summary>
    /// Releases what it holds on the GPU.
    /// </summary>
    public void Dispose()
    {
        _pass.Dispose();
        _wordmark?.Texture.Dispose();
    }

    #endregion

    #region Drawing

    /// <summary>
    /// One frame over all of <paramref name="target"/>: the load at <paramref name="progress"/> (0..1) in the step <paramref name="step"/>, with
    /// <paramref name="kenshiTip"/> on a load that is not <see cref="LoadingGoal.Home"/>.
    /// </summary>
    internal void Draw(GpuTexture target, int width, int height, float progress, string step, string kenshiTip, float opacity)
    {
        bool toWorld = Goal != LoadingGoal.Title;
        if (toWorld) TakeSketch();
        Follow(progress);

        float s = MathF.Min(width / 1600f, height / 900f);
        var place = new UiRect((width - SketchField.Width * s) / 2, (height - SketchField.Height * s) / 2 - 26 * s, SketchField.Width * s, SketchField.Height * s);
        _pass.Draw(target, width, height, place, s, _done, opacity);

        _renderer.BeginFrame(width, height);
        _renderer.PushOpacity(opacity);
        if (toWorld)
        {
            DrawGoal(height, s);
            DrawTip(height, s, kenshiTip);
        }

        DrawProgress(width, height, s, progress, step);
        _renderer.Flush(target);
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
    /// The wordmark over how far the load is and its running step, at the right; a long step goes on below.
    /// </summary>
    void DrawProgress(int width, int height, float s, float progress, string step)
    {
        int percent = (int)Math.Clamp(MathF.Round(progress * 100), 0, 100);
        string text = percent == 100 || step.Length == 0 ? Loc.Tr("Ready") : Loc.Tr("{1}%, preparing: {2}", percent, Loc.Tr(step));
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
