using System.Numerics;
using System.Runtime.InteropServices;
using Meitou.Data.Textures;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// The grids of numbers a loading picture is drawn from (<see cref="SketchMaker"/>): one value a point of the drawing, row by row.
/// </summary>
static class SketchField
{
    /// <summary>
    /// The drawing's size, whatever the picture's.
    /// </summary>
    internal const int Width = 1600, Height = 900, Count = Width * Height;

    /// <summary>
    /// The lightness (0..1) of <paramref name="picture"/> at the drawing's size, each point the mean of what it covers, times <paramref name="gain"/>.
    /// </summary>
    internal static float[] Grey(RgbaImage picture, float gain)
    {
        var grey = new float[Count];
        float across = picture.Width / (float)Width, down = picture.Height / (float)Height;
        for (int i = 0; i < Count; i++)
        {
            float left = i % Width * across, top = i / Width * down;
            grey[i] = Math.Clamp(Mean(picture, left, top, left + across, top + down) * gain, 0, 1);
        }

        return grey;
    }

    /// <summary>
    /// The mean lightness of a rectangle of <paramref name="picture"/>, the pixels at its edges counted by the part inside.
    /// </summary>
    static float Mean(RgbaImage picture, float left, float top, float right, float bottom)
    {
        float sum = 0, whole = 0;
        for (int y = (int)top; y < bottom && y < picture.Height; y++)
        {
            float tall = MathF.Min(bottom, y + 1) - MathF.Max(top, y);
            for (int x = (int)left; x < right && x < picture.Width; x++)
            {
                float part = tall * (MathF.Min(right, x + 1) - MathF.Max(left, x));
                int at = (y * picture.Width + x) * 4;
                sum += part * (picture.Pixels[at] * 0.30f + picture.Pixels[at + 1] * 0.59f + picture.Pixels[at + 2] * 0.11f);
                whole += part;
            }
        }

        return whole > 0 ? sum / (whole * 255) : 0;
    }

    /// <summary>
    /// <paramref name="values"/> blurred by a Gaussian of <paramref name="sigma"/> points, the edges held. The strokes follow slopes of blurs this
    /// small, for which <see cref="MapTitleArt"/>'s box blurs are too coarse.
    /// </summary>
    internal static float[] Blur(float[] values, float sigma)
    {
        int reach = Math.Max(1, (int)(sigma * 3));
        var weights = Weights(reach, sigma);
        float[] across = new float[Count], down = new float[Count], row = new float[Width + 2 * reach];
        for (int y = 0; y < Height; y++)
        {
            var from = values.AsSpan(y * Width, Width);
            row.AsSpan(0, reach).Fill(from[0]);
            from.CopyTo(row.AsSpan(reach));
            row.AsSpan(reach + Width).Fill(from[^1]);
            for (int k = 0; k < weights.Length; k++) AddScaled(row.AsSpan(k, Width), weights[k], across.AsSpan(y * Width, Width));
        }

        for (int y = 0; y < Height; y++)
            for (int k = 0; k < weights.Length; k++)
                AddScaled(across.AsSpan(Math.Clamp(y + k - reach, 0, Height - 1) * Width, Width), weights[k], down.AsSpan(y * Width, Width));

        return down;
    }

    /// <summary>
    /// The Gaussian's weights from -<paramref name="reach"/> to <paramref name="reach"/>, which add up to 1.
    /// </summary>
    static float[] Weights(int reach, float sigma)
    {
        float[] weights = [.. Enumerable.Range(-reach, 2 * reach + 1).Select(k => MathF.Exp(-k * k / (2 * sigma * sigma)))];
        float sum = weights.Sum();
        return [.. weights.Select(w => w / sum)];
    }

    /// <summary>
    /// Adds <paramref name="from"/> times <paramref name="scale"/> to <paramref name="to"/>.
    /// </summary>
    static void AddScaled(ReadOnlySpan<float> from, float scale, Span<float> to)
    {
        var wideFrom = MemoryMarshal.Cast<float, Vector<float>>(from);
        var wideTo = MemoryMarshal.Cast<float, Vector<float>>(to);
        for (int i = 0; i < wideTo.Length; i++) wideTo[i] += wideFrom[i] * scale;
        for (int i = wideTo.Length * Vector<float>.Count; i < to.Length; i++) to[i] += from[i] * scale;
    }

    /// <summary>
    /// How fast <paramref name="values"/> change at each point, across and down.
    /// </summary>
    internal static (float[] Across, float[] Down) Slopes(float[] values)
    {
        float[] across = new float[Count], down = new float[Count];
        for (int y = 0; y < Height; y++)
        {
            int above = Math.Max(0, y - 1), below = Math.Min(Height - 1, y + 1);
            for (int x = 0; x < Width; x++)
            {
                int before = Math.Max(0, x - 1), after = Math.Min(Width - 1, x + 1), at = y * Width + x;
                across[at] = (values[y * Width + after] - values[y * Width + before]) / (after - before);
                down[at] = (values[below * Width + x] - values[above * Width + x]) / (below - above);
            }
        }

        return (across, down);
    }

    /// <summary>
    /// The length of each point's slope (<see cref="Slopes"/>).
    /// </summary>
    internal static float[] Steepness((float[] Across, float[] Down) slopes)
    {
        var steep = new float[Count];
        for (int i = 0; i < Count; i++) steep[i] = new Vector2(slopes.Across[i], slopes.Down[i]).Length();
        return steep;
    }

    /// <summary>
    /// Smoothstep of <paramref name="value"/> between <paramref name="from"/> and <paramref name="to"/>.
    /// </summary>
    internal static float Rise(float from, float to, float value)
    {
        float t = Math.Clamp((value - from) / (to - from), 0, 1);
        return t * t * (3 - 2 * t);
    }
}
