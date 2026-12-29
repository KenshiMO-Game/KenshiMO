using System.Numerics;
using Meitou.Data.Gameplay.Bodies;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Combat;
using static Meitou.Tests.Bodies.BodyFixtures;
using static Meitou.Tests.Combat.CombatFixtures;
using SimWorld = Meitou.Simulation.World;

namespace Meitou.Tests.Combat;

/// <summary>
/// The pair's combat experience multiplier (<see cref="ICombatExperienceFilter"/>).
/// </summary>
public class CombatExperienceFilterTests
{
    sealed class Filter(Func<float, float> answer) : ICombatExperienceFilter
    {
        public float Scale(SimWorld world, CharacterId attacker, CharacterId defender, float scale) => answer(scale);
    }

    static readonly StatsEnumerated[] Watched =
    [
        StatsEnumerated.MeleeAttack, StatsEnumerated.MeleeDefence, StatsEnumerated.Katanas, StatsEnumerated.Strength, StatsEnumerated.Toughness,
        StatsEnumerated.Dexterity, StatsEnumerated.Dodge,
    ];

    /// <summary>
    /// What two fighters learned in a fight, in melee or with the first one shooting.
    /// </summary>
    static (float Total, float Victim) Learned(Func<float, float>? answer, bool bolts)
    {
        var combat = new CombatSystem(KatanaTechniques(), Constants, BaseGame, BodyOptions.Default, DuelFixture.Lengths, new CombatOptions { RecordLog = true });
        ITickSystem[] extra = answer is null ? [] : [new Filter(answer)];
        using var world = new SimWorld(new WorldSettings { Seed = 3, Threads = 2, PublishSnapshots = false, MinPartitionSize = 1 },
            new OpenGroundWalkability((_, _) => 150), [combat, Senses(combat), .. extra]);
        var first = bolts ? RangedTests.Shooter(80, 80, 20) : new Combatant().MakeCold();
        var second = new Combatant { Toughness = 20 }.MakeCold();
        var a = world.Characters.Spawn(new CharacterHot { Position = new Vector3(1000, 150, 1000), Health = 100 }, first, 0);
        var b = world.Characters.Spawn(new CharacterHot { Position = new Vector3(bolts ? 1250 : 1014, 150, 1000), Health = 100 }, second, 1);
        float[] before = [.. Watched.Select(s => first.Stats![s]), .. Watched.Select(s => second.Stats![s])];
        world.Commands.Enqueue(new AttackOrder([a], b) { Tick = 0 });
        if (!bolts) world.Commands.Enqueue(new AttackOrder([b], a) { Tick = 0 });
        world.RunTicks(bolts ? 600 : 400);

        Assert.Contains(combat.Log, e => e.Ranged == bolts && e.Outcome == BlowOutcome.Hit);
        float[] after = [.. Watched.Select(s => first.Stats![s]), .. Watched.Select(s => second.Stats![s])];
        float[] gained = [.. after.Zip(before, (x, y) => x - y)];
        return (gained.Sum(), gained[Watched.Length..].Sum());
    }

    /// <summary>
    /// 0 teaches neither fighter, a smaller scale teaches less, and a fault leaves the game's own gains.
    /// </summary>
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void The_filter_scales_what_a_pair_learns(bool bolts)
    {
        var own = Learned(null, bolts);
        Assert.True(own.Victim > 0);
        Assert.Equal(0, Learned(_ => 0, bolts).Victim);
        if (!bolts) Assert.Equal(0, Learned(_ => 0, bolts).Total);
        Assert.InRange(Learned(s => s * 0.5f, bolts).Victim, own.Victim * 0.3f, own.Victim * 0.7f);
        Assert.Equal(own.Victim, Learned(_ => float.NaN, bolts).Victim);
        Assert.Equal(own.Victim, Learned(_ => throw new InvalidOperationException("test"), bolts).Victim);
    }
}
