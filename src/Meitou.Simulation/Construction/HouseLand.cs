using System.Numerics;
using Meitou.Data.Gameplay.Construction;

namespace Meitou.Simulation.Construction;

/// <summary>
/// The land the town houses of human factions give their owners (<see cref="IHouseRule.LandRadius"/>, docs/modding.md "Town houses"): who may build
/// where, what each player is told of it, and which buildings stand on a house's land and so go with it. Engine API, not in the original.
/// </summary>
sealed class HouseLand(HouseRules rules)
{
    #region Plots

    /// <summary>
    /// Guards the kept plots and views: publishing asks from several threads.
    /// </summary>
    readonly Lock _gate = new();

    /// <summary>
    /// The plots as read on a tick, with the owners' revision they were read at.
    /// </summary>
    (long Tick, long Owners, BuildLand? Land) _read = (-1, -1, null);

    /// <summary>
    /// Where human factions may build in <paramref name="world"/> now; null when no rule says. Read once a tick, and again when a house changes
    /// hands within it. Any thread.
    /// </summary>
    internal BuildLand? Of(World world)
    {
        if (!rules.Active) return null;

        lock (_gate)
        {
            long owners = world.Fixtures.OwnersRevision;
            if (_read.Tick != world.Tick || _read.Owners != owners) _read = (world.Tick, owners, Read(world));

            return _read.Land;
        }
    }

    /// <summary>
    /// Reads the plots from the houses and the rules.
    /// </summary>
    BuildLand? Read(World world)
    {
        bool only = rules.BuildOnLandOnly(world);
        var plots = new List<LandPlot>();
        foreach (string house in world.Fixtures.TownHouses(world))
        {
            if (PlotOf(world, house, HouseCap.OwnerOf(world, house)) is { } plot) plots.Add(plot);
        }

        return only || plots.Count > 0 ? new BuildLand(only, plots) : null;
    }

    /// <summary>
    /// The plot of <paramref name="house"/> in the hands of <paramref name="owner"/>; null when it gives no land or no human faction holds it.
    /// </summary>
    LandPlot? PlotOf(World world, string house, int owner)
    {
        if (HouseRules.AskOf(world, house, owner) is not { } ask) return null;

        float radius = rules.LandRadius(world, ask);
        return radius > 0 ? new LandPlot(house, owner, ask.Position, radius) : null;
    }

    #endregion

    #region Buildings on it

    /// <summary>
    /// Whether <paramref name="site"/> stands on the land of a house of its owner. It joins no outpost and does not decay in the open.
    /// </summary>
    internal bool Holds(World world, BuildSite site) =>
        site.LevelPlacement is null && Of(world)?.IsOwn(new Vector2(site.Position.X, site.Position.Z), site.Owner) == true;

    /// <summary>
    /// The buildings standing in the open on the land of <paramref name="house"/>, whoever owns them: they change hands with it. One of an outpost
    /// is the outpost's.
    /// </summary>
    internal bool GoesWith(World world, BuildSite root, string house)
    {
        if (root is not { LevelPlacement: null, TownBuilt: false, Container: null, Carried: null, Town: 0 }) return false;

        return Of(world)?.PlotAt(new Vector2(root.Position.X, root.Position.Z)) is { } plot && plot.House == house;
    }

    #endregion

    #region Told to the players

    /// <summary>
    /// The land each faction was last told of, kept as the same object while it says the same.
    /// </summary>
    readonly Dictionary<int, BuildLand> _views = [];

    /// <summary>
    /// What a player of <paramref name="faction"/> is told: its plots and those overlapping them (<see cref="BuildLand.For"/>); null when no rule
    /// says where to build. Any thread.
    /// </summary>
    internal BuildLand? ViewOf(World world, int faction)
    {
        if (Of(world) is not { } land) return null;

        var view = land.For(faction);
        lock (_gate)
        {
            if (_views.TryGetValue(faction, out var kept) && kept.Same(view)) return kept;

            return _views[faction] = view;
        }
    }

    #endregion
}
