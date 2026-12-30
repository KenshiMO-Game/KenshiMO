using System.Numerics;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// Finds the strokes a hand would draw a picture with: its outlines, followed along the edges, and the hatching of its shadows. A stroke is a list of
/// points of the drawing (<see cref="SketchField"/>).
/// </summary>
sealed class SketchTracer
{
    #region Edges

    /// <summary>
    /// How strong an edge is at each point: 1 for the strongest hundredth.
    /// </summary>
    readonly float[] _strength;

    /// <summary>
    /// The blurred squares and product of the slopes: which way the picture runs round each point.
    /// </summary>
    readonly float[] _acrossSquared, _downSquared, _product;

    /// <summary>
    /// The hand's chance.
    /// </summary>
    readonly Random _random;

    /// <summary>
    /// Reads the edges of a picture of lightness <paramref name="grey"/>.
    /// </summary>
    internal SketchTracer(float[] grey, Random random)
    {
        _random = random;
        var slopes = SketchField.Slopes(SketchField.Blur(grey, 1.6f));
        var (across, down) = slopes;
        _acrossSquared = SketchField.Blur(Products(across, across), 2.6f);
        _downSquared = SketchField.Blur(Products(down, down), 2.6f);
        _product = SketchField.Blur(Products(across, down), 2.6f);
        _strength = SketchField.Steepness(slopes);

        var sorted = (float[])_strength.Clone();
        Array.Sort(sorted);
        float strongest = MathF.Max(sorted[(int)(SketchField.Count * 0.99f)], 1e-6f);
        for (int i = 0; i < _strength.Length; i++) _strength[i] /= strongest;
    }

    /// <summary>
    /// The products of two grids, point by point.
    /// </summary>
    static float[] Products(float[] a, float[] b)
    {
        var products = new float[a.Length];
        for (int i = 0; i < a.Length; i++) products[i] = a[i] * b[i];
        return products;
    }

    /// <summary>
    /// The way the picture's edges and hairs run at a point, of length 1.
    /// </summary>
    Vector2 Along(int at)
    {
        float angle = 0.5f * MathF.Atan2(2 * _product[at], _acrossSquared[at] - _downSquared[at]) + MathF.PI / 2;
        return new(MathF.Cos(angle), MathF.Sin(angle));
    }

    /// <summary>
    /// How clearly it runs that way, 0..1.
    /// </summary>
    float Clearness(int at)
    {
        float difference = _acrossSquared[at] - _downSquared[at], sum = _acrossSquared[at] + _downSquared[at];
        return MathF.Sqrt(difference * difference + 4 * _product[at] * _product[at]) / (sum + 1e-6f);
    }

    #endregion

    #region Outlines

    /// <summary>
    /// The least strength an outline starts at and the least it goes on along.
    /// </summary>
    const float StartStrength = 0.16f, LeastStrength = 0.085f;

    /// <summary>
    /// The points between two steps of an outline, and the most points one goes on for each way.
    /// </summary>
    const float Step = 2, LongestReach = 340;

    /// <summary>
    /// The outlines and how strong each is at its start, the strongest first.
    /// </summary>
    internal List<(Vector2[] Points, float Strength)> Outlines()
    {
        var used = new bool[SketchField.Count];
        var outlines = new List<(Vector2[], float)>();
        foreach (int at in Starts())
        {
            if (used[at]) continue;

            var points = Through(at, used);
            if (points.Count < 5) continue;

            foreach (var point in points) MarkUsed(used, point);
            if (_random.NextSingle() < 0.5f) points.Reverse();
            outlines.Add(([.. points], _strength[at]));
        }

        return outlines;
    }

    /// <summary>
    /// The points an outline can start at, on the ridges of the edges, the strongest first.
    /// </summary>
    int[] Starts()
    {
        const int width = SketchField.Width;
        var starts = new List<int>();
        for (int at = width; at < SketchField.Count - width; at++)
        {
            float here = _strength[at];
            if (here <= StartStrength) continue;

            bool ridge = here >= _strength[at - width] && here >= _strength[at + width] || here >= _strength[at - 1] && here >= _strength[at + 1];
            if (ridge) starts.Add(at);
        }

        int[] sorted = [.. starts];
        Array.Sort([.. starts.Select(at => -_strength[at])], sorted);
        return sorted;
    }

    /// <summary>
    /// The outline through a point: what lies one way from it, backwards, then what lies the other way.
    /// </summary>
    List<Vector2> Through(int at, bool[] used)
    {
        var start = new Vector2(at % SketchField.Width, at / SketchField.Width);
        List<Vector2> forth = Follow(start, 1, used), back = Follow(start, -1, used);
        if (forth.Count == 0 || back.Count < 2) return forth;

        var ahead = forth.Count > 1 ? forth[1] - start : Vector2.UnitX;
        if (Vector2.Dot(ahead, back[1] - start) >= 0) return forth;   // both went the same way

        back.Reverse();
        back.RemoveAt(back.Count - 1);
        back.AddRange(forth);
        return back;
    }

    /// <summary>
    /// Follows an edge from <paramref name="at"/> until it fades, turns a corner, meets another stroke or the hand tires.
    /// </summary>
    List<Vector2> Follow(Vector2 at, float sense, bool[] used)
    {
        var points = new List<Vector2>();
        var way = Vector2.Zero;
        while (points.Count * Step < LongestReach)
        {
            int x = (int)at.X, y = (int)at.Y, index = y * SketchField.Width + x;
            if (x <= 2 || y <= 2 || x >= SketchField.Width - 3 || y >= SketchField.Height - 3) break;
            if (_strength[index] < LeastStrength || used[index]) break;

            var along = Along(index) * sense;
            if (Vector2.Dot(along, way) < 0) along = -along;
            if (points.Count > 0 && Vector2.Dot(along, way) < 0.55f) break;

            way = points.Count > 0 ? Vector2.Normalize(along + way) : along;
            points.Add(at);
            at += way * Step;
        }

        return points;
    }

    /// <summary>
    /// Keeps other outlines two points away from <paramref name="point"/>.
    /// </summary>
    static void MarkUsed(bool[] used, Vector2 point)
    {
        for (int y = (int)point.Y - 2; y <= (int)point.Y + 2; y++) used.AsSpan(y * SketchField.Width + (int)point.X - 2, 5).Fill(true);
    }

    #endregion

    #region Hatching

    /// <summary>
    /// The distance between two lines of hatching.
    /// </summary>
    const float Spacing = 7.5f;

    /// <summary>
    /// Short lines side by side where <paramref name="tone"/> is at least <paramref name="least"/>: along <paramref name="slant"/>, bent by
    /// <paramref name="bend"/> (0..1) towards the way the picture runs where that is clear (hair, cloth), about <paramref name="length"/> long.
    /// </summary>
    internal List<Vector2[]> Hatching(float[] tone, float least, Vector2 slant, float bend, float length)
    {
        var lines = new List<Vector2[]>();
        for (float y = 0; y < SketchField.Height; y += Spacing)
            for (float x = 0; x < SketchField.Width; x += Spacing * 3.2f)
            {
                var middle = new Vector2(x + Spread(Spacing * 1.5f), y + Spread(Spacing * 0.5f));
                if (Read(tone, middle) < least) continue;

                var line = HatchLine(tone, least * 0.6f, middle, Lean(middle, slant, bend), length * (0.9f + Spread(0.35f)));
                if (line.Count > 1) lines.Add([.. line]);
            }

        return lines;
    }

    /// <summary>
    /// The angle of the hatching at <paramref name="middle"/>.
    /// </summary>
    float Lean(Vector2 middle, Vector2 slant, float bend)
    {
        int at = (int)middle.Y * SketchField.Width + (int)middle.X;
        var along = Along(at);
        if (Vector2.Dot(along, slant) < 0) along = -along;

        var way = Vector2.Lerp(slant, along, SketchField.Rise(0.45f, 0.8f, Clearness(at)) * bend);
        return MathF.Atan2(way.Y, way.X) + Spread(0.09f);
    }

    /// <summary>
    /// One slightly curved line about <paramref name="middle"/>: its first run of points where <paramref name="tone"/> is over <paramref name="least"/>.
    /// </summary>
    List<Vector2> HatchLine(float[] tone, float least, Vector2 middle, float angle, float length)
    {
        const float step = 6;
        float curve = Spread(0.004f);
        var line = new List<Vector2>();
        var at = middle - new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * (length / 2);
        for (int i = 0; i <= (int)(length / step); i++)
        {
            if (Read(tone, at) > least) line.Add(at);
            else if (line.Count > 0) break;

            at += new Vector2(MathF.Cos(angle), MathF.Sin(angle)) * step;
            angle += curve * step;
        }

        return line;
    }

    /// <summary>
    /// The value of <paramref name="field"/> at a place; -1 outside of the drawing.
    /// </summary>
    static float Read(float[] field, Vector2 at) =>
        at.X >= 0 && at.Y >= 0 && at.X < SketchField.Width && at.Y < SketchField.Height ? field[(int)at.Y * SketchField.Width + (int)at.X] : -1;

    /// <summary>
    /// A chance number from -<paramref name="reach"/> to <paramref name="reach"/>.
    /// </summary>
    float Spread(float reach) => (_random.NextSingle() * 2 - 1) * reach;

    #endregion
}
