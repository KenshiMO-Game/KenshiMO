using System.Numerics;
using Meitou.Simulation.Player;

namespace Meitou.Simulation.Construction;

/// <summary>
/// A town house a human faction would take (<see cref="IHouseRule"/>): the faction, the building's key and where it stands.
/// </summary>
public readonly record struct HouseAsk(PlayerFaction Taker, string Building, Vector3 Position);

/// <summary>
/// A system that says which town houses human factions may take and what a city asks for them (docs/modding.md "Town houses"). Engine API, not in the
/// original.
/// </summary>
public interface IHouseRule : ITickSystem
{
    /// <summary>
    /// What the city asks for the house, handed <paramref name="price"/>, the engine's or the rule's before; null: not for sale. It is what the
    /// building's panel shows and what the purchase takes. Any thread: quick, thread-safe, a pure read of state the tick has settled. A throw leaves
    /// the price as it was.
    /// </summary>
    long? CityPrice(World world, in HouseAsk ask, long price) => price;

    /// <summary>
    /// Why the faction may not take the house, as its player reads it; null allows it. Asked serially for every way to take one that
    /// <see cref="HouseCap"/> covers: bought from the city, bought or rented on the house market, accepted as an offer, claimed from a dissolved
    /// clan. <paramref name="held"/>: the other town houses the faction holds in the world.
    /// </summary>
    string? Refuse(World world, in HouseAsk ask, int held) => null;
}

/// <summary>
/// The world's house rules (<see cref="IHouseRule"/>).
/// </summary>
sealed class HouseRules : IHookHolder
{
    /// <summary>
    /// The registered rules.
    /// </summary>
    readonly ParallelHooks<IHouseRule> _hooks = new(0x484F5553, "house rule");

    /// <summary>
    /// Registers <paramref name="system"/> when it is a rule.
    /// </summary>
    public void Register(ITickSystem system, int systemIndex) => _hooks.Register(system, systemIndex);

    /// <summary>
    /// Adds the faulted rules to the world's state hash.
    /// </summary>
    public void HashFaults(ref StateHasher hash) => _hooks.HashFaults(ref hash);

    /// <summary>
    /// The city's price of house <paramref name="building"/> for <paramref name="faction"/> after every rule, in load order; null when it is not for
    /// sale. Any thread.
    /// </summary>
    internal long? CityPrice(World world, string building, int faction, long? price)
    {
        if (price is null || !_hooks.Active || AskOf(world, building, faction) is not { } ask) return price;

        for (int i = 0; i < _hooks.Count && price is not null; i++)
        {
            if (!_hooks.Asked(i, world.Tick)) continue;

            try
            {
                price = _hooks[i].CityPrice(world, ask, price.Value);
            }
            catch (Exception e)
            {
                _hooks.Threw(i, world.Tick, e);
            }
        }

        return price;
    }

    /// <summary>
    /// Whether a rule keeps <paramref name="faction"/> from taking house <paramref name="building"/>, telling the seat of <paramref name="command"/>
    /// why.
    /// </summary>
    internal bool Refuses(World world, string building, int faction, SimCommand command)
    {
        if (!_hooks.Active || AskOf(world, building, faction) is not { } ask) return false;

        int held = HouseCap.Held(world, town: null, faction, building);
        for (int i = 0; i < _hooks.Count; i++)
        {
            if (!_hooks.Asked(i, world.Tick)) continue;

            try
            {
                if (_hooks[i].Refuse(world, ask, held) is not { } why) continue;

                world.Post(command, why);
                return true;
            }
            catch (Exception e)
            {
                _hooks.Threw(i, world.Tick, e);
            }
        }

        return false;
    }

    /// <summary>
    /// The question about <paramref name="building"/>; null for a faction no human plays and a building that stands nowhere.
    /// </summary>
    static HouseAsk? AskOf(World world, string building, int faction)
    {
        if (world.Players.Of(faction) is not { } taker) return null;

        return (world.Fixtures.PropertyPosition(building) ?? world.Buildings.Find(building)?.Position) is { } at ? new(taker, building, at) : null;
    }
}
