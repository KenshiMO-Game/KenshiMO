using System.Numerics;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// One stroke and when it is drawn: its first point at <paramref name="From"/> and its last at <paramref name="To"/>, in parts of the whole drawing.
/// </summary>
readonly record struct TimedStroke(Vector2[] Points, float From, float To);

/// <summary>
/// Shares strokes among several hands that draw at once, each going on to a stroke near its last, so a drawing grows as one made by hand does.
/// </summary>
sealed class SketchHands(Random random)
{
    /// <summary>
    /// What moving to another stroke costs a hand, in points drawn.
    /// </summary>
    const int Pause = 3;

    /// <summary>
    /// Each hand's strokes one after another, spread from <paramref name="from"/> to <paramref name="to"/>.
    /// </summary>
    static IEnumerable<TimedStroke> Time(IEnumerable<List<Vector2[]>> hands, float from, float to)
    {
        foreach (var hand in hands)
        {
            float total = hand.Sum(Cost), done = 0;
            foreach (var stroke in hand)
            {
                float start = float.Lerp(from, to, done / total), end = float.Lerp(from, to, (done + stroke.Length) / total);
                yield return new(stroke, start, end);
                done += Cost(stroke);
            }
        }
    }

    /// <summary>
    /// How long a stroke takes a hand, in points.
    /// </summary>
    static float Cost(Vector2[] stroke) => stroke.Length + Pause;

    /// <summary>
    /// Outlines: each hand goes on to the free stroke nearest to where its last one ended.
    /// </summary>
    internal IEnumerable<TimedStroke> Nearest(IReadOnlyList<Vector2[]> strokes, int hands, float from, float to)
    {
        var free = strokes.ToList();
        var middles = free.ConvertAll(Middle);
        var (work, load, at) = (NewHands(hands), new float[hands], Enumerable.Range(0, hands).Select(_ => Anywhere()).ToArray());
        while (free.Count > 0)
        {
            int hand = Array.IndexOf(load, load.Min()), next = 0;
            for (int i = 1; i < free.Count; i++)
                if (Vector2.DistanceSquared(middles[i], at[hand]) < Vector2.DistanceSquared(middles[next], at[hand])) next = i;

            work[hand].Add(free[next]);
            load[hand] += Cost(free[next]);
            at[hand] = free[next][^1];
            (free[next], middles[next]) = (free[^1], middles[^1]);
            free.RemoveAt(free.Count - 1);
            middles.RemoveAt(middles.Count - 1);
        }

        return Time(work, from, to);
    }

    /// <summary>
    /// Hatching: each hand fills one patch of about <paramref name="patch"/> points after another, its lines in order along <paramref name="order"/>.
    /// </summary>
    internal IEnumerable<TimedStroke> Patches(IReadOnlyList<Vector2[]> strokes, int hands, float patch, Vector2 order, float from, float to)
    {
        Vector2[] centres = [.. Enumerable.Range(0, (int)(SketchField.Count / (patch * patch))).Select(_ => Anywhere())];
        var patches = strokes
            .GroupBy(stroke => Array.IndexOf(centres, centres.MinBy(centre => Vector2.DistanceSquared(centre, Middle(stroke)))))
            .Select(group => group.OrderBy(stroke => Vector2.Dot(Middle(stroke), order)).ToArray())
            .ToArray();
        random.Shuffle(patches);

        var (work, load) = (NewHands(hands), new float[hands]);
        foreach (var lines in patches)
        {
            int hand = Array.IndexOf(load, load.Min());
            work[hand].AddRange(lines);
            load[hand] += lines.Sum(Cost);
        }

        return Time(work, from, to);
    }

    /// <summary>
    /// <paramref name="count"/> hands with nothing to draw yet.
    /// </summary>
    static List<Vector2[]>[] NewHands(int count) => [.. Enumerable.Range(0, count).Select(_ => new List<Vector2[]>())];

    /// <summary>
    /// The point halfway along a stroke.
    /// </summary>
    static Vector2 Middle(Vector2[] stroke) => stroke[stroke.Length / 2];

    /// <summary>
    /// A chance point of the drawing.
    /// </summary>
    Vector2 Anywhere() => new(random.NextSingle() * SketchField.Width, random.NextSingle() * SketchField.Height);
}
