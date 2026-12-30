using System.Numerics;
using Meitou.Data.Ui;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// A footprint of the walk.
/// </summary>
/// <param name="At">The middle of the road's dash it becomes.</param>
/// <param name="Along">How far along the walk it is.</param>
/// <param name="Angle">The way it points, in radians.</param>
/// <param name="Side">1 for the right foot, -1 for the left.</param>
readonly record struct Footprint(Vector2 At, float Along, float Angle, int Side);

/// <summary>
/// A road of the walk: how far along it ends and the box round it.
/// </summary>
readonly record struct WalkLeg(float End, UiRect Box);

/// <summary>
/// The walk of the loading screen towards the title: the roads of the title's map one after another, with a footprint on every dash. Places are in
/// units of the title's 1600x900 frame.
/// </summary>
sealed class WalkRoute
{
    /// <summary>
    /// A town this near to the walk is one it passes.
    /// </summary>
    const float TownReach = 12;

    /// <summary>
    /// The footprints in order.
    /// </summary>
    internal List<Footprint> Prints { get; } = [];

    /// <summary>
    /// The roads in order.
    /// </summary>
    internal List<WalkLeg> Legs { get; } = [];

    /// <summary>
    /// The towns the walk passes and how far along each is reached.
    /// </summary>
    internal List<(HomeTown Town, Vector2 At, float Along)> Towns { get; } = [];

    /// <summary>
    /// The length of the walk.
    /// </summary>
    internal float Length { get; }

    /// <summary>
    /// The walk over the roads of <paramref name="home"/>.
    /// </summary>
    internal WalkRoute(HomeFile home)
    {
        var points = new List<(Vector2 At, float Along)>();
        foreach (var road in home.Roads ?? [])
        {
            var line = MapTitleArt.RoadLine(road).Select(MapTitleArt.OnFrame).ToArray();
            if (line.Length < 2) continue;

            Length = AddRoad(line, Length, points);
        }

        foreach (var town in home.Towns ?? [])
        {
            var at = MapTitleArt.OnFrame(MapTitleArt.OnMap(town.X, town.Z));
            var passed = points.Where(p => Vector2.Distance(p.At, at) < TownReach).ToArray();
            if (passed.Length > 0) Towns.Add((town, at, passed.MinBy(p => Vector2.Distance(p.At, at)).Along));
        }
    }

    /// <summary>
    /// Walks <paramref name="line"/> from <paramref name="from"/> on; returns how far along it ends.
    /// </summary>
    float AddRoad(Vector2[] line, float from, List<(Vector2 At, float Along)> points)
    {
        float along = 0, next = MapTitleArt.DashMiddle;
        Vector2 low = line[0], high = line[0];
        points.Add((line[0], from));
        for (int i = 1; i < line.Length; i++)
        {
            var step = line[i] - line[i - 1];
            float length = step.Length();
            for (; next <= along + length; next += MapTitleArt.DashPitch)
            {
                var at = line[i - 1] + step * ((next - along) / length);
                Prints.Add(new(at, from + next, MathF.Atan2(step.Y, step.X), Prints.Count % 2 == 0 ? 1 : -1));
            }

            along += length;
            points.Add((line[i], from + along));
            (low, high) = (Vector2.Min(low, line[i]), Vector2.Max(high, line[i]));
        }

        Legs.Add(new(from + along, new(low.X, low.Y, high.X - low.X, high.Y - low.Y)));
        return from + along;
    }
}
