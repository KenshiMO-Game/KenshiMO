using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Combat;
using Meitou.Simulation.Factions;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using SimWorld = Meitou.Simulation.World;

namespace Meitou.Tests.Simulation;

/// <summary>
/// Harm between human factions under mutual war with an <see cref="IPlayerHarmRule"/> (docs/modding.md "Player harm").
/// </summary>
public class PlayerHarmTests
{
    /// <summary>
    /// A rule that answers by the pair, or throws.
    /// </summary>
    sealed class Rule(Func<HarmAsk, HarmAnswer> answer) : IPlayerHarmRule
    {
        public HarmAnswer MayHarm(SimWorld world, in HarmAsk ask) => answer(ask);
        public string? Reason(SimWorld world, in HarmAsk ask) => "safe here";
    }

    /// <summary>
    /// Two clans side by side under mutual war, with <paramref name="rule"/> when given.
    /// </summary>
    static (SimWorld World, PopulationData Data, CharacterId A, CharacterId B) Two(Func<HarmAsk, HarmAnswer>? rule)
    {
        var db = SyntheticTown.Database(anatomy: true, items: true);
        var data = SyntheticTown.Data(db);
        var walk = new OpenGroundWalkability(SyntheticTown.Ground);
        var systems = SyntheticTown.Standard(data, walk, StandardParts.All, new PopulationSettings { CheckEveryTicks = 1, FastZoneHopping = false });
        ITickSystem[] extra = rule is null ? [] : [new Rule(rule)];
        var world = new SimWorld(new WorldSettings { Seed = 5, Threads = 2 }, walk, [.. systems.Systems, .. extra]);
        var squad = systems.Population!.StartPlayer(world, NewGameStart.From(db.Find("40-t")!));
        world.RunTicks(2);
        var seat = ServerTown.JoinClan(world);
        ServerTown.Give(world, new MutualWarCommand(true) { Tick = world.Tick });

        var a = squad.Members[0];
        var b = world.Squads.Find(seat.Squad)!.Members[0];
        world.Characters.Next[b.Slot].Position = world.Characters.Next[a.Slot].Position + new System.Numerics.Vector3(15, 0, 0);
        world.RunTicks(1);

        return (world, systems.Population.Data, a, b);
    }

    static int Faction(SimWorld world, CharacterId id) => world.Characters.Cold(id.Slot)!.Faction;

    static void Attack(SimWorld world, CharacterId attacker, CharacterId target)
    {
        ServerTown.Give(world, new AttackOrder([attacker], target)
        {
            Picked = true, Unprovoked = true, Tick = world.Tick, Seat = world.Players.Seats.First(s => s.Faction == world.Players.Of(Faction(world, attacker))).Id,
        });
        world.RunTicks(300);
    }

    /// <summary>
    /// Without a rule, or with one that refuses or throws, mutual war stops the attack; with one that allows, both fight and no war is offered.
    /// </summary>
    [Theory]
    [InlineData("none", false)]
    [InlineData("defaults", false)]
    [InlineData("forbids", false)]
    [InlineData("throws", false)]
    [InlineData("allows", true)]
    public void A_rule_alone_decides_the_harm_without_a_war(string kind, bool fights)
    {
        Func<HarmAsk, HarmAnswer>? rule = kind switch
        {
            "none" => null, "defaults" => _ => HarmAnswer.Default, "forbids" => _ => HarmAnswer.Forbid,
            "throws" => _ => throw new InvalidOperationException("test"), _ => _ => HarmAnswer.Allow,
        };
        var (world, data, a, b) = Two(rule);
        using var _ = world;
        var combat = world.SystemOf<CombatSystem>()!;

        Attack(world, a, b);

        // The synthetic town has no techniques, so no blow falls: a fight is read from whom each one has taken on.
        Assert.Equal(fights ? b.Slot : -1, combat.StateOf(a).TargetSlot);
        Assert.Equal(fights ? a.Slot : -1, combat.StateOf(b).TargetSlot);   // the victim defends itself
        Assert.NotEqual(FactionTreaty.War, data.Relations.Treaty(Faction(world, a), Faction(world, b)));
        Assert.Equal(kind == "none", world.Players.Wars.Proposals.Count > 0);   // the engine's own refusal proposes a war; a rule's world does not
    }

    /// <summary>
    /// A rule lifts the shield for the direction it allows, not for the other, for combat and property alike.
    /// </summary>
    [Fact]
    public void The_permission_has_a_direction()
    {
        int harmer = -1;
        var (world, _, a, b) = Two(ask => ask.Harmer.Index == harmer ? HarmAnswer.Allow : HarmAnswer.Default);
        using var _ = world;
        harmer = Faction(world, a);

        Assert.False(ClanShield.Shields(world, a.Slot, b.Slot));
        Assert.True(ClanShield.Shields(world, b.Slot, a.Slot));
        Assert.False(ClanShield.ShieldsNonCombat(world, a.Slot, b.Slot));
        Assert.True(ClanShield.ShieldsNonCombat(world, b.Slot, a.Slot));
        var at = world.Characters.Next[a.Slot].Position;
        Assert.False(ClanShield.ShieldsProperty(world, world.Characters.Cold(a.Slot)!, Faction(world, b), at));
        Assert.True(ClanShield.ShieldsProperty(world, world.Characters.Cold(b.Slot)!, Faction(world, a), at));
    }

    /// <summary>
    /// Forbid holds at war too, and the rule sees where the two stand: a safe place keeps them apart, elsewhere their war goes on.
    /// </summary>
    [Fact]
    public void A_safe_place_holds_even_at_war()
    {
        float edge = float.MaxValue;
        var (world, data, a, b) = Two(ask => ask.VictimAt is { } at && at.X < edge ? HarmAnswer.Forbid : HarmAnswer.Default);
        using var _ = world;
        data.Relations.SetTreaty(Faction(world, a), Faction(world, b), FactionTreaty.War);

        Assert.True(ClanShield.Shields(world, a.Slot, b.Slot));
        edge = float.MinValue;
        Assert.False(ClanShield.Shields(world, a.Slot, b.Slot));
    }
}
