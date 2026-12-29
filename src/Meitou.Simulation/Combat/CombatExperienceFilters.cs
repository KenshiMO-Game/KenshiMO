namespace Meitou.Simulation.Combat;

/// <summary>
/// A system that scales the combat experience two characters give each other (docs/modding.md "Combat experience"): asked for every blow that lands,
/// is blocked or is dodged and for every bolt that hits, before either side's gains, with the sparring multiplier already in. The answer scales every
/// stat of both sides, the toughness of a knock-out included. It runs on any thread, concurrently, so it must be quick, thread-safe and a pure read of
/// state the tick has settled. A throw or an answer that is negative or not finite leaves the scale as it came; the system is still asked for the rest
/// of that tick, not from the next, and the fault enters the state hash. Engine API of the KenshiMO fork, not in the original.
/// </summary>
public interface ICombatExperienceFilter : ITickSystem
{
    /// <summary>
    /// The multiplier of what <paramref name="attacker"/> and <paramref name="defender"/> learn from this exchange (0: nothing), from
    /// <paramref name="scale"/>, the one the earlier filters left.
    /// </summary>
    float Scale(World world, CharacterId attacker, CharacterId defender, float scale);
}

/// <summary>
/// The world's combat experience filters (<see cref="ICombatExperienceFilter"/>); any thread.
/// </summary>
sealed class CombatExperienceFilters : IHookHolder
{
    /// <summary>
    /// The registered filters.
    /// </summary>
    readonly ParallelHooks<ICombatExperienceFilter> _hooks = new(0x43585046, "combat experience filter");

    /// <summary>
    /// Registers <paramref name="system"/> when it is a filter.
    /// </summary>
    public void Register(ITickSystem system, int systemIndex) => _hooks.Register(system, systemIndex);

    /// <summary>
    /// Adds the faulted filters to the world's state hash.
    /// </summary>
    public void HashFaults(ref StateHasher hash) => _hooks.HashFaults(ref hash);

    /// <summary>
    /// The XP multiplier of an exchange between two slots: the sparring one, then every filter not faulted before this tick.
    /// </summary>
    internal float Scale(World world, int attacker, int defender)
    {
        float scale = world.Players.Sparring.XpFactor(world, attacker, defender);
        if (!_hooks.Active) return scale;

        var (a, d) = (world.Characters.IdOf(attacker), world.Characters.IdOf(defender));
        for (int i = 0; i < _hooks.Count && scale > 0; i++)
        {
            if (!_hooks.Asked(i, world.Tick)) continue;
            try
            {
                float answer = _hooks[i].Scale(world, a, d, scale);
                if (float.IsFinite(answer) && answer >= 0) scale = answer;
                else _hooks.Threw(i, world.Tick, new InvalidOperationException($"answered {answer}"));
            }
            catch (Exception e)
            {
                _hooks.Threw(i, world.Tick, e);
            }
        }

        return scale;
    }
}
