using System.Numerics;
using Meitou.Data.Textures;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// A picture as a drawing that draws itself (<see cref="SketchPass"/>).
/// </summary>
/// <param name="Layers">What each point ends with: red, how much pencil; green, how much ink.</param>
/// <param name="Times">When its strokes pass, in parts of the whole drawing: red, the pencil; green and blue, the ink's first and second pass.</param>
sealed record Sketch(RgbaImage Layers, RgbaImage Times);

/// <summary>
/// Turns one of the game's loading pictures into a drawing in pencil and ink: the outlines first in pencil, then in ink, then the shadows in hatching that
/// thickens until it closes. Made on the player's own computer from their own copy: nothing of the game's is shipped. Takes a second or two.
/// </summary>
sealed class SketchMaker
{
    #region Tones

    /// <summary>
    /// How much ink each point ends with, and how much pencil.
    /// </summary>
    readonly float[] _tone, _pencil;

    /// <summary>
    /// The picture's lightness.
    /// </summary>
    readonly float[] _grey;

    /// <summary>
    /// The hands' chance: the same drawing each time.
    /// </summary>
    readonly Random _random;

    /// <summary>
    /// Reads the tones of <paramref name="picture"/>, <paramref name="gain"/> times as light; <paramref name="darkGround"/>: its black ground is paper.
    /// </summary>
    SketchMaker(RgbaImage picture, float gain, bool darkGround)
    {
        _random = new(picture.Width + picture.Pixels[picture.Pixels.Length / 2]);
        _grey = SketchField.Grey(picture, gain);
        if (darkGround)
        {
            var broad = SketchField.Blur(_grey, 6);
            for (int i = 0; i < _grey.Length; i++)
                if (broad[i] < 0.06f) _grey[i] = 1;
        }

        (_tone, _pencil) = Tones(_grey);
    }

    /// <summary>
    /// The drawing of <paramref name="picture"/> (<see cref="SketchMaker(RgbaImage, float, bool)"/>).
    /// </summary>
    internal static Sketch Make(RgbaImage picture, float gain, bool darkGround)
    {
        var maker = new SketchMaker(picture, gain, darkGround);
        var layers = Pack(maker._pencil, maker._tone, new float[SketchField.Count]);
        return new(layers, maker.Times());
    }

    /// <summary>
    /// The ink and the pencil of a picture of lightness <paramref name="grey"/>, both fading out towards an uneven border.
    /// </summary>
    static (float[] Tone, float[] Pencil) Tones(float[] grey)
    {
        float[] tone = new float[grey.Length], pencil = new float[grey.Length];
        var around = SketchField.Blur(grey, 5);
        var steep = SketchField.Steepness(SketchField.Slopes(SketchField.Blur(grey, 2.2f)));
        for (int i = 0; i < grey.Length; i++)
        {
            float x = i % SketchField.Width, y = i / SketchField.Width, border = Border(x, y);
            if (border <= 0) continue;

            float line = Math.Clamp((around[i] - grey[i]) * 7, 0, 1) + Math.Clamp(steep[i] * 9, 0, 1) * 0.6f;
            float shade = MathF.Pow(Math.Clamp(1.02f - grey[i], 0, 1), 1.15f);
            float engraved = 0.5f * MathF.Sin((x + y * 0.9f + MapTitleArt.Noise(x / 60, y / 60) * 14) * 1.15f);
            float middle = SketchField.Rise(0.18f, 0.6f, shade) * (1 - SketchField.Rise(0.72f, 0.95f, shade));
            tone[i] = Math.Clamp(shade * 1.05f + engraved * 0.34f * middle + line * 0.25f, 0, 0.96f) * border;

            float grain = 0.55f + 0.45f * MapTitleArt.Noise(x / 2, y / 2);
            pencil[i] = Math.Clamp(Math.Clamp(line, 0, 1) * grain * 0.8f * border, 0, 1);
        }

        return (tone, pencil);
    }

    /// <summary>
    /// How much of the drawing is left at a point: all inside, none at the edge, with a border as uneven as a hand leaves it.
    /// </summary>
    static float Border(float x, float y)
    {
        float inside = MathF.Min(MathF.Min(x, SketchField.Width - 1 - x) * 0.9f, MathF.Min(y * 1.1f, (SketchField.Height - 1 - y) * 0.55f));
        float uneven = (MapTitleArt.Noise(x / 90 + 40, y / 90) - 0.5f) * 90 + (MapTitleArt.Noise(x / 14 + 80, y / 14) - 0.5f) * 30;
        return SketchField.Rise(6, 120, inside + uneven);
    }

    #endregion

    #region Strokes

    /// <summary>
    /// The time of a point no stroke has passed.
    /// </summary>
    const float Never = float.PositiveInfinity;

    /// <summary>
    /// The two slants of the hatching.
    /// </summary>
    static readonly Vector2 Rising = new(0.669f, -0.743f), Falling = new(0.743f, 0.669f);

    /// <summary>
    /// The hatching's stamps, thin at first: how far into the thickening each comes, and its width.
    /// </summary>
    static readonly (float Delay, float Width)[] Thickening = [(0, 2), (0.35f, 3.6f), (0.7f, 6), (1, 11)];

    /// <summary>
    /// When each point is drawn, for <see cref="Sketch.Times"/>.
    /// </summary>
    RgbaImage Times()
    {
        var tracer = new SketchTracer(_grey, _random);
        var hands = new SketchHands(_random);
        var (main, middle, fine) = Ranked(tracer.Outlines());
        var soft = SketchField.Blur(_tone, 3);

        var pencil = NewTimes();
        Stamp(pencil, hands.Nearest(main, 7, 0, 0.13f), 13, tapered: false);
        Stamp(pencil, hands.Nearest(middle, 10, 0.07f, 0.23f), 13, tapered: false);
        Stamp(pencil, hands.Nearest(fine, 14, 0.17f, 0.31f), 13, tapered: false);
        FillGaps(pencil, _pencil, 0.016f, late: 0.31f);

        var pen = NewTimes();
        Stamp(pen, hands.Nearest(main, 6, 0.14f, 0.42f), 4.2f, tapered: true);
        Stamp(pen, hands.Nearest(middle, 9, 0.32f, 0.60f), 4.2f, tapered: true);
        Stamp(pen, hands.Nearest(fine, 14, 0.50f, 0.72f), 4.2f, tapered: true);

        var first = (float[])pen.Clone();
        Hatch(first, hands.Patches(tracer.Hatching(soft, 0.07f, Rising, 0.85f, 64), 11, 150, Falling, 0.33f, 0.74f), 0.14f);
        FillGaps(first, _tone, 0.02f, late: 0.9f);

        float[] second = [.. pen.Select(time => time + 0.05f)];
        Hatch(second, hands.Patches(tracer.Hatching(soft, 0.40f, Falling, 0.50f, 46), 11, 130, Rising, 0.55f, 0.89f), 0.10f);
        FillGaps(second, _tone, 0.02f, late: 0.97f);
        for (int i = 0; i < second.Length; i++)
            if (soft[i] < 0.4f) second[i] = first[i] + 0.03f;   // a light shadow takes one pass

        return Pack(pencil, first, second);
    }

    /// <summary>
    /// The outlines in three parts of about the same length: the long and strong, the middling and the fine ones.
    /// </summary>
    static (Vector2[][] Main, Vector2[][] Middle, Vector2[][] Fine) Ranked(List<(Vector2[] Points, float Strength)> outlines)
    {
        Vector2[][] sorted = [.. outlines.OrderByDescending(o => o.Points.Length * (0.5f + o.Strength)).Select(o => o.Points)];
        float total = sorted.Sum(points => (float)points.Length), sum = 0;
        int main = 0, middle = 0;
        for (int i = 0; i < sorted.Length; i++)
        {
            sum += sorted[i].Length;
            if (sum < total * 0.34f) main = i + 1;
            if (sum < total * 0.70f) middle = i + 1;
        }

        return (sorted[..main], sorted[main..middle], sorted[middle..]);
    }

    /// <summary>
    /// A drawing no stroke has passed yet.
    /// </summary>
    static float[] NewTimes()
    {
        var times = new float[SketchField.Count];
        Array.Fill(times, Never);
        return times;
    }

    /// <summary>
    /// Hatching: the same lines again and again, each time thicker and later, up to <paramref name="delay"/> after the first.
    /// </summary>
    static void Hatch(float[] times, IEnumerable<TimedStroke> lines, float delay)
    {
        TimedStroke[] all = [.. lines];
        foreach (var (part, width) in Thickening)
            Stamp(times, all.Select(line => line with { From = line.From + part * delay, To = line.To + part * delay }), width, tapered: true);
    }

    /// <summary>
    /// Passes <paramref name="strokes"/> over the drawing, <paramref name="width"/> wide: where several pass, the first counts.
    /// </summary>
    static void Stamp(float[] times, IEnumerable<TimedStroke> strokes, float width, bool tapered)
    {
        foreach (var (points, from, to) in strokes)
            for (int i = 0; i + 1 < points.Length; i++)
            {
                float along = (i + 0.5f) / (points.Length - 1);
                float wide = tapered ? width * MathF.Min(1, 0.45f + 1.6f * MathF.Min(along * 1.6f, 1 - along)) : width;
                Stamp(times, points[i], points[i + 1], MathF.Max(1, MathF.Round(wide)) / 2, float.Lerp(from, to, along));
            }
    }

    /// <summary>
    /// Passes a pen of <paramref name="radius"/> from <paramref name="a"/> to <paramref name="b"/> at <paramref name="time"/>.
    /// </summary>
    static void Stamp(float[] times, Vector2 a, Vector2 b, float radius, float time)
    {
        Vector2 low = Vector2.Min(a, b), high = Vector2.Max(a, b), line = b - a;
        int left = Math.Max(0, (int)MathF.Ceiling(low.X - radius)), right = Math.Min(SketchField.Width - 1, (int)(high.X + radius));
        int top = Math.Max(0, (int)MathF.Ceiling(low.Y - radius)), bottom = Math.Min(SketchField.Height - 1, (int)(high.Y + radius));
        float length = MathF.Max(line.LengthSquared(), 1e-6f);
        for (int y = top; y <= bottom; y++)
            for (int x = left; x <= right; x++)
            {
                ref float at = ref times[y * SketchField.Width + x];
                if (at <= time) continue;

                var from = new Vector2(x, y) - a;
                float t = Math.Clamp(Vector2.Dot(from, line) / length, 0, 1);
                if ((from - line * t).LengthSquared() <= radius * radius) at = time;
            }
    }

    /// <summary>
    /// Gives the points of <paramref name="layer"/> over <paramref name="least"/> no stroke passed the time of the nearest that did, a little later the
    /// further it is; <paramref name="late"/> to those with none near.
    /// </summary>
    static void FillGaps(float[] times, float[] layer, float least, float late)
    {
        const int reach = 14;
        var gaps = Enumerable.Range(0, times.Length).Where(i => times[i] == Never && layer[i] > least).ToList();
        for (int round = 0; round < reach && gaps.Count > 0; round++)
        {
            var found = gaps.ConvertAll(i => Beside(times, i) + 0.004f);
            for (int k = 0; k < gaps.Count; k++) times[gaps[k]] = found[k];
            gaps.RemoveAll(i => times[i] != Never);
        }

        for (int i = 0; i < times.Length; i++)
            if (times[i] == Never) times[i] = late;
    }

    /// <summary>
    /// The earliest time of the four points beside <paramref name="at"/>.
    /// </summary>
    static float Beside(float[] times, int at)
    {
        float left = at % SketchField.Width > 0 ? times[at - 1] : Never, right = (at + 1) % SketchField.Width > 0 ? times[at + 1] : Never;
        float above = at >= SketchField.Width ? times[at - SketchField.Width] : Never;
        float below = at < times.Length - SketchField.Width ? times[at + SketchField.Width] : Never;
        return MathF.Min(MathF.Min(left, right), MathF.Min(above, below));
    }

    #endregion

    /// <summary>
    /// Three grids as the red, green and blue of a picture.
    /// </summary>
    static RgbaImage Pack(float[] red, float[] green, float[] blue)
    {
        var image = new RgbaImage(SketchField.Width, SketchField.Height);
        for (int i = 0; i < red.Length; i++)
        {
            var c = Vector3.Clamp(new(red[i], green[i], blue[i]), Vector3.Zero, Vector3.One) * 255 + new Vector3(0.5f);
            image.Pixels[i * 4] = (byte)c.X;
            image.Pixels[i * 4 + 1] = (byte)c.Y;
            image.Pixels[i * 4 + 2] = (byte)c.Z;
            image.Pixels[i * 4 + 3] = 255;
        }

        return image;
    }
}
