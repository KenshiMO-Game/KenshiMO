using System.Numerics;
using Meitou.Simulation.Population;

namespace Meitou.Simulation.Construction;

/// <summary>
/// A town house a human faction holds, as its owner or its tenant: the building's key, the faction, where it stands and what its city asks for one
/// like it, whole (<see cref="HouseHoldings.PriceOf"/>).
/// </summary>
public readonly record struct HeldHouse(string Building, int Owner, Vector3 Position, long Price);

/// <summary>
/// The town houses human factions hold, for mods (docs/modding.md "Town houses"). Serial phases only.
/// </summary>
public static class HouseHoldings
{
    /// <summary>
    /// Every town house of <paramref name="world"/> a human faction holds, in registration order.
    /// </summary>
    public static List<HeldHouse> Of(World world)
    {
        List<HeldHouse> held = [];
        foreach (string house in world.Fixtures.TownHouses(world))
        {
            if (HouseRules.AskOf(world, house, HouseCap.OwnerOf(world, house)) is { } ask)
                held.Add(new(house, ask.Taker.Index, ask.Position, PriceOf(world, house)));
        }

        return held;
    }

    /// <summary>
    /// What the city of town house <paramref name="building"/> asks for one like it, whole and before any mod's rule; 0 for no town house.
    /// </summary>
    public static long PriceOf(World world, string building) =>
        world.Fixtures.WholePrice(world, world.SystemOf<PopulationSystem>()?.Data, building) ?? 0;
}
