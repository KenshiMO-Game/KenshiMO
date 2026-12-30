using System.Numerics;

namespace Meitou.Data.Gameplay.Construction;

/// <summary>
/// The land of one town house a human faction holds: the circle round it where its owner may build (docs/modding.md "Town houses").
/// </summary>
public readonly record struct LandPlot(string House, int Owner, Vector3 Centre, float Radius);

/// <summary>
/// Where human factions may build under a server's house rules (docs/modding.md "Town houses"; engine API, not in the original). A pure rule: the
/// host judges the ghost with it and the simulation the plans on Confirm. <paramref name="Only"/>: nobody builds off the plots, a campfire and a camp
/// bed aside.
/// </summary>
public sealed record BuildLand(bool Only, IReadOnlyList<LandPlot> Plots)
{
    /// <summary>
    /// The plot <paramref name="at"/> (X/Z) lies on: of those holding it the one whose house is nearest, so two neighbours share the ground
    /// between their houses; null for none.
    /// </summary>
    public LandPlot? PlotAt(Vector2 at)
    {
        LandPlot? best = null;
        float bestDistance = float.MaxValue;
        foreach (var plot in Plots)
        {
            float distance = DistanceSquared(plot, at);
            if (distance > plot.Radius * plot.Radius || distance >= bestDistance) continue;

            best = plot;
            bestDistance = distance;
        }

        return best;
    }

    /// <summary>
    /// Whether <paramref name="at"/> lies on the land of a house of <paramref name="faction"/>: no town keeps it from building there.
    /// </summary>
    public bool IsOwn(Vector2 at, int faction) => PlotAt(at) is { } plot && plot.Owner == faction;

    /// <summary>
    /// Why <paramref name="faction"/> may not put <paramref name="building"/> at <paramref name="at"/>: another house's land, or, with
    /// <see cref="Only"/>, ground that is no land of its own. Furniture and nodes in a building of its own (<paramref name="inOwnBuilding"/>) stand
    /// wherever that building does.
    /// </summary>
    public PlacementFailure Block(BuildingBuildData building, Vector2 at, int faction, bool inOwnBuilding)
    {
        ArgumentNullException.ThrowIfNull(building);
        if (inOwnBuilding && (building.IsInteriorFurniture || building.IsNode)) return PlacementFailure.None;
        if (PlotAt(at) is { } plot) return plot.Owner == faction ? PlacementFailure.None : PlacementFailure.OthersLand;

        return Only && !BuildingBuildData.IsTemporaryCamp(building.Id) ? PlacementFailure.NoLand : PlacementFailure.None;
    }

    /// <summary>
    /// What <paramref name="faction"/> needs to know to judge its own ghosts: its plots and those overlapping them, never where the other houses are.
    /// </summary>
    public BuildLand For(int faction) => new(Only, [.. Plots.Where(p => p.Owner == faction || Plots.Any(own => own.Owner == faction && Overlap(own, p)))]);

    /// <summary>
    /// Whether <paramref name="other"/> says the same as this one, plot by plot.
    /// </summary>
    public bool Same(BuildLand other)
    {
        ArgumentNullException.ThrowIfNull(other);
        return Only == other.Only && Plots.SequenceEqual(other.Plots);
    }

    /// <summary>
    /// Whether two plots share ground.
    /// </summary>
    static bool Overlap(LandPlot a, LandPlot b)
    {
        float reach = a.Radius + b.Radius;
        return DistanceSquared(a, new Vector2(b.Centre.X, b.Centre.Z)) < reach * reach;
    }

    /// <summary>
    /// The squared distance (X/Z) from the plot's house to <paramref name="at"/>.
    /// </summary>
    static float DistanceSquared(LandPlot plot, Vector2 at) => Vector2.DistanceSquared(new Vector2(plot.Centre.X, plot.Centre.Z), at);
}
