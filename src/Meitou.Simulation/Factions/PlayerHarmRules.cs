using Meitou.Simulation.Player;

namespace Meitou.Simulation.Factions;

/// <summary>
/// A system asked whether one human faction may harm another without a war between them (docs/modding.md "Player harm"): attack, loot, rob, kidnap or
/// cage. True lifts the shield of mutual war and Open War (<see cref="ClanShield"/>) for that direction only; it starts no war and changes no
/// relation. It is not asked when the two are at war, are the same faction, or one is dissolved. Any one rule that allows is enough. It runs on any
/// thread, concurrently, so it must be quick, thread-safe and a pure read of state the tick has settled. A throw allows nothing; the rule is still
/// asked for the rest of that tick, not from the next, and the fault enters the state hash. Engine API, not in the original.
/// </summary>
public interface IPlayerHarmRule : ITickSystem
{
    /// <summary>
    /// Whether <paramref name="harmer"/> may harm the people and property of <paramref name="victim"/> without a war.
    /// </summary>
    bool MayHarm(World world, PlayerFaction harmer, PlayerFaction victim);
}

/// <summary>
/// The world's player harm rules (<see cref="IPlayerHarmRule"/>); any thread.
/// </summary>
sealed class PlayerHarmRules : IHookHolder
{
    /// <summary>
    /// The registered rules.
    /// </summary>
    readonly ParallelHooks<IPlayerHarmRule> _hooks = new(0x48524D52, "player harm rule");

    /// <summary>
    /// Registers <paramref name="system"/> when it is a rule.
    /// </summary>
    public void Register(ITickSystem system, int systemIndex) => _hooks.Register(system, systemIndex);

    /// <summary>
    /// Adds the faulted rules to the world's state hash.
    /// </summary>
    public void HashFaults(ref StateHasher hash) => _hooks.HashFaults(ref hash);

    /// <summary>
    /// Whether a rule not faulted before this tick lets <paramref name="harmer"/> harm <paramref name="victim"/>; false without one. Any thread.
    /// </summary>
    internal bool Allow(World world, PlayerFaction harmer, PlayerFaction victim)
    {
        for (int i = 0; i < _hooks.Count; i++)
        {
            if (_hooks.Asked(i, world.Tick) && Allows(world, i, harmer, victim)) return true;
        }

        return false;
    }

    /// <summary>
    /// One rule's answer; false (and faulted) when it throws.
    /// </summary>
    bool Allows(World world, int i, PlayerFaction harmer, PlayerFaction victim)
    {
        try
        {
            return _hooks[i].MayHarm(world, harmer, victim);
        }
        catch (Exception e)
        {
            _hooks.Threw(i, world.Tick, e);
            return false;
        }
    }
}
