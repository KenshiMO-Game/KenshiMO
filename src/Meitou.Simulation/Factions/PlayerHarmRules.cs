using System.Numerics;
using Meitou.Simulation.Player;

namespace Meitou.Simulation.Factions;

/// <summary>
/// A player harm rule's answer (<see cref="IPlayerHarmRule"/>).
/// </summary>
public enum HarmAnswer : byte
{
    /// <summary>
    /// The engine's own rule: harm needs a war where mutual war or Open War asks for one.
    /// </summary>
    Default,

    /// <summary>
    /// Allowed without a war.
    /// </summary>
    Allow,

    /// <summary>
    /// Kept apart, even at war.
    /// </summary>
    Forbid,
}

/// <summary>
/// A harm one human faction would do another (<see cref="IPlayerHarmRule"/>): the two factions, where the harmer stands and where the harmed
/// character stands (last tick's positions); null for a harmed site, item or carried body, and both null when only the factions are compared.
/// </summary>
public readonly record struct HarmAsk(PlayerFaction Harmer, PlayerFaction Victim, Vector3? HarmerAt, Vector3? VictimAt)
{
    /// <summary>
    /// The harm is putting the body the harmer carries into a cage.
    /// </summary>
    public bool Caging { get; init; }
}

/// <summary>
/// A system asked whether one human faction may harm another (docs/modding.md "Player harm"): attack, loot, rob, kidnap or cage. It lifts or lays
/// the shield of mutual war and Open War (<see cref="ClanShield"/>) for that direction only, starts no war and changes no relation. It is not asked
/// for the same faction or a dissolved one. The first rule with an answer other than <see cref="HarmAnswer.Default"/> decides. It runs on any
/// thread, concurrently, so it must be quick, thread-safe and a pure read of state the tick has settled. A throw answers Default; the rule is still
/// asked for the rest of that tick, not from the next, and the fault enters the state hash. Engine API, not in the original.
/// </summary>
public interface IPlayerHarmRule : ITickSystem
{
    /// <summary>
    /// Whether the harm <paramref name="ask"/> names may be done.
    /// </summary>
    HarmAnswer MayHarm(World world, in HarmAsk ask);

    /// <summary>
    /// What the player reads when an order is refused by this rule's <see cref="HarmAnswer.Forbid"/>; null for the engine's own line.
    /// </summary>
    string? Reason(World world, in HarmAsk ask) => null;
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
    /// Whether any rule is registered.
    /// </summary>
    internal bool Active => _hooks.Active;

    /// <summary>
    /// The first answer other than Default of the rules not faulted before this tick; Default without one. Any thread.
    /// </summary>
    internal HarmAnswer Answer(World world, in HarmAsk ask) => Decide(world, ask, out _);

    /// <summary>
    /// The line of the rule that forbids <paramref name="ask"/>; null when none does or it has none.
    /// </summary>
    internal string? Reason(World world, in HarmAsk ask)
    {
        if (Decide(world, ask, out int rule) != HarmAnswer.Forbid) return null;

        try
        {
            return _hooks[rule].Reason(world, ask);
        }
        catch (Exception e)
        {
            _hooks.Threw(rule, world.Tick, e);
            return null;
        }
    }

    /// <summary>
    /// <see cref="Answer"/> and the rule that gave it, -1 for none.
    /// </summary>
    HarmAnswer Decide(World world, in HarmAsk ask, out int rule)
    {
        for (rule = 0; rule < _hooks.Count; rule++)
        {
            if (_hooks.Asked(rule, world.Tick) && Ask(world, rule, ask) is not HarmAnswer.Default and var answer) return answer;
        }

        rule = -1;
        return HarmAnswer.Default;
    }

    /// <summary>
    /// One rule's answer; Default (and faulted) when it throws.
    /// </summary>
    HarmAnswer Ask(World world, int i, in HarmAsk ask)
    {
        try
        {
            return _hooks[i].MayHarm(world, ask);
        }
        catch (Exception e)
        {
            _hooks.Threw(i, world.Tick, e);
            return HarmAnswer.Default;
        }
    }
}
