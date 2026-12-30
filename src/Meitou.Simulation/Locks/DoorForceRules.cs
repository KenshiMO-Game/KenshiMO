namespace Meitou.Simulation.Locks;

/// <summary>
/// A way a character forces a locked door (docs/game/locks.md "Lockpicking", "Cutting and breaking", "Bash door").
/// </summary>
public enum DoorForce : byte
{
    /// <summary>
    /// Picking its lock.
    /// </summary>
    Pick,
    /// <summary>
    /// Cutting its lock with a tool.
    /// </summary>
    Cut,
    /// <summary>
    /// Breaking it by strength, at once.
    /// </summary>
    Break,
    /// <summary>
    /// Bashing it, blow by blow.
    /// </summary>
    Bash,
}

/// <summary>
/// A human faction's character forcing a door of another faction (<see cref="IDoorForceRule"/>): the door, who forces it, whether from inside its
/// building, and how.
/// </summary>
public readonly record struct DoorForceAsk(Fixture Door, CharacterId Forcer, bool Inside, DoorForce Way);

/// <summary>
/// A system that says how hard the doors are for the characters of human factions to force (docs/modding.md "Forcing doors"); everyone else forces
/// them as the game has it. Engine API, not in the original.
/// </summary>
public interface IDoorForceRule : ITickSystem
{
    /// <summary>
    /// The level the lock of <paramref name="door"/> counts as, handed <paramref name="level"/>, its own or the rule's before: what a human faction's
    /// picker rolls against and every panel shows. Any thread: quick, thread-safe, a pure read. A throw leaves the level as it was.
    /// </summary>
    int LockLevel(World world, Fixture door, int level) => level;

    /// <summary>
    /// Why the door cannot be forced this way now, as the forcer's player reads it; null allows it. Asked serially, when a way in is planned and on
    /// every update of the work, the walk to the door included.
    /// </summary>
    string? Refuse(World world, in DoorForceAsk ask) => null;

    /// <summary>
    /// How many times the usual work it takes, handed <paramref name="effort"/>, the rule's before (1 without one): the time of a pick or a cut, the
    /// strength of a break, the blows of a bash. Asked serially, once for each update, try or blow at the door, so it also tells who is at it.
    /// </summary>
    float Effort(World world, in DoorForceAsk ask, float effort) => effort;
}

/// <summary>
/// The world's door rules (<see cref="IDoorForceRule"/>).
/// </summary>
sealed class DoorForceRules : IHookHolder
{
    /// <summary>
    /// The least and the most <see cref="EffortOf"/> gives.
    /// </summary>
    const float MinEffort = 0.01f, MaxEffort = 1000;

    /// <summary>
    /// The registered rules.
    /// </summary>
    readonly ParallelHooks<IDoorForceRule> _hooks = new(0x444F4F52, "door force rule");

    /// <summary>
    /// Registers <paramref name="system"/> when it is a rule.
    /// </summary>
    public void Register(ITickSystem system, int systemIndex) => _hooks.Register(system, systemIndex);

    /// <summary>
    /// Adds the faulted rules to the world's state hash.
    /// </summary>
    public void HashFaults(ref StateHasher hash) => _hooks.HashFaults(ref hash);

    /// <summary>
    /// The level the lock of <paramref name="fixture"/> counts as after every rule, in load order: its own for anything but a door; 0 without a
    /// lock. Any thread.
    /// </summary>
    internal int LevelOf(World world, Fixture fixture)
    {
        int level = fixture.Lock?.Level ?? 0;
        if (!_hooks.Active || fixture is not { Kind: FixtureKind.Door, Lock: not null }) return level;

        return Math.Clamp(_hooks.Fold(world.Tick, level, (rule, was) => rule.LockLevel(world, fixture, was)), 0, 100);
    }

    /// <summary>
    /// The level of <see cref="LevelOf"/> for a human faction's <paramref name="picker"/>, the lock's own for anyone else.
    /// </summary>
    internal int LevelFor(World world, CharacterCold picker, Fixture fixture) =>
        picker.IsPlayer ? LevelOf(world, fixture) : fixture.Lock?.Level ?? 0;

    /// <summary>
    /// The first rule's word against the character in <paramref name="s"/> forcing <paramref name="fixture"/> this <paramref name="way"/>; null when
    /// none has one. Serial.
    /// </summary>
    internal string? Refusal(World world, int s, Fixture fixture, DoorForce way)
    {
        if (AskOf(world, s, fixture, way) is not { } ask) return null;

        return _hooks.Fold<string?>(world.Tick, null, (rule, why) => why ?? rule.Refuse(world, ask));
    }

    /// <summary>
    /// How many times the usual work <paramref name="fixture"/> takes the character in <paramref name="s"/> this <paramref name="way"/>, after every
    /// rule in load order. Serial.
    /// </summary>
    internal float EffortOf(World world, int s, Fixture fixture, DoorForce way)
    {
        if (AskOf(world, s, fixture, way) is not { } ask) return 1;

        float effort = _hooks.Fold(world.Tick, 1f, (rule, was) => rule.Effort(world, ask, was));
        return float.IsNaN(effort) ? 1 : Math.Clamp(effort, MinEffort, MaxEffort);
    }

    /// <summary>
    /// The question about the character in <paramref name="s"/>; null without rules, for anything but a door, for one of no human faction and at a
    /// door of its own.
    /// </summary>
    DoorForceAsk? AskOf(World world, int s, Fixture fixture, DoorForce way)
    {
        if (!_hooks.Active || fixture.Kind != FixtureKind.Door) return null;
        if (world.Characters.Cold(s) is not { IsPlayer: true } c || c.Faction == fixture.Owner) return null;

        return new(fixture, world.Characters.IdOf(s), world.Sight.BuildingOf(s) == fixture.Building, way);
    }
}
