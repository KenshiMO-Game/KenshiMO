namespace Meitou.Simulation.Construction;

/// <summary>
/// The server's house cap (docs/simulation.md "House cap", <b>Engine</b>, Meitou only; <see cref="World.MaxHousesPerTown"/>): a human faction
/// holding the most houses one town allows takes no other house there, by buying it from the town or on the house market, renting it, accepting
/// it as an offer or claiming it from a dissolved clan. A house it owns, lives in as a tenant or rents out counts; an operator's gift does not ask.
/// The code mods' rules (<see cref="IHouseRule"/>) are asked in the same places.
/// </summary>
static class HouseCap
{
    /// <summary>
    /// Whether the cap or a mod's rule keeps <paramref name="faction"/> from taking house <paramref name="building"/>, telling the seat of
    /// <paramref name="command"/> why; false for a faction no human plays and for a building of no town.
    /// </summary>
    internal static bool Refuses(World world, string building, int faction, SimCommand command)
    {
        if (world.Players.Of(faction) is null || world.Fixtures.TownSiteOf(world, building) is not { } town) return false;
        if (world.HouseRules.Refuses(world, building, faction, command)) return true;

        int cap = world.MaxHousesPerTown;
        if (cap <= 0) return false;

        int held = Held(world, town, faction, building);
        if (held < cap) return false;

        world.Post(command, Loc.Tr("Your faction already holds {1,num} houses in this town, the most this server allows.", held));
        return true;
    }

    /// <summary>
    /// How many houses of town site <paramref name="town"/> (null: of every town) <paramref name="faction"/> holds, <paramref name="except"/> left
    /// out.
    /// </summary>
    internal static int Held(World world, int? town, int faction, string except)
    {
        int held = 0;
        foreach (string house in world.Fixtures.TownHouses(world))
        {
            if (house == except || town is not null && world.Fixtures.TownSiteOf(world, house) != town) continue;
            if (Holds(world, house, faction)) held++;
        }

        return held;
    }

    /// <summary>
    /// Whether <paramref name="faction"/> owns <paramref name="house"/> (as its tenant too) or rents it out.
    /// </summary>
    static bool Holds(World world, string house, int faction) =>
        OwnerOf(world, house) == faction || world.Players.Leases.LandlordOf(house) == faction;

    /// <summary>
    /// The faction owning <paramref name="house"/>, its tenant while it is rented out; -1 for none.
    /// </summary>
    internal static int OwnerOf(World world, string house) => world.Buildings.Find(house)?.Owner ?? world.Fixtures.OwnerOf(house);
}
