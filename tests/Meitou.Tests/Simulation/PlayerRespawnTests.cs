using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Bodies;
using Meitou.Simulation.Population;
using SimWorld = Meitou.Simulation.World;

namespace Meitou.Tests.Simulation;

/// <summary>
/// A dead player character brought back elsewhere (<see cref="PlayerRespawn"/>).
/// </summary>
public class PlayerRespawnTests
{
    static (SimWorld World, PopulationData Data, CharacterId Who) One()
    {
        var db = SyntheticTown.Database(anatomy: true, items: true);
        var data = SyntheticTown.Data(db);
        var walk = new OpenGroundWalkability(SyntheticTown.Ground);
        var systems = SyntheticTown.Standard(data, walk, StandardParts.All, new PopulationSettings { CheckEveryTicks = 1, FastZoneHopping = false });
        var world = new SimWorld(new WorldSettings { Seed = 5, Threads = 2 }, walk, systems.Systems);
        var squad = systems.Population!.StartPlayer(world, NewGameStart.From(db.Find("40-t")!));
        world.RunTicks(2);
        return (world, data, squad.Members[0]);
    }

    static string AnyItem(PopulationData data) =>
        data.Db.OfType(Meitou.Data.Fcs.FcsRecordType.Item).Select(r => r.StringId).First(id => data.Items.Create(id, 1) is not null);

    /// <summary>
    /// The living are left alone; the dead rises at the place, in a living squad, and what it carried lies where it fell, kept from the limit.
    /// </summary>
    [Fact]
    public void The_dead_rises_elsewhere_and_its_things_stay()
    {
        var (world, data, who) = One();
        using var _ = world;
        var cold = world.Characters.Cold(who.Slot)!;
        string record = AnyItem(data);
        cold.Inventory!.Items.Clear();
        Assert.True(cold.Inventory.Add(data.Items.Create(record, 1)!));
        var fell = world.Characters.Next[who.Slot].Position;
        var at = fell + new Vector3(200, 0, 0);

        world.RunOperatorStep(() => Assert.Null(PlayerRespawn.Respawn(world, who, at, keepWorn: false, [])));
        Assert.Single(cold.Inventory.Items);

        Deaths.Kill(world, [who]);
        world.RunTicks(2);
        Assert.True(cold.Medical!.Dead);

        world.GroundItems.Limit = 1;
        (Vector3 Fell, int Stacks)? done = null;
        world.RunOperatorStep(() => done = PlayerRespawn.Respawn(world, who, at, keepWorn: false, [new RespawnItem(record)]));
        world.RunTicks(5);

        Assert.Equal(1, done!.Value.Stacks);
        Assert.False(cold.Medical.Dead);
        Assert.True(Vector3.Distance(at, world.Characters.Next[who.Slot].Position) < 20);
        Assert.False(world.Squads.Find(cold.SquadId)!.Dead);
        Assert.Single(cold.Inventory.Items);
        for (int i = 0; i < 3; i++) world.GroundItems.Drop(data.Items.Create(record, 1)!, fell, 0);
        Assert.Single(world.GroundItems.All, g => g.Remains && Vector3.Distance(g.Position, fell) < 20);
        Assert.Equal(2, world.GroundItems.Count);   // the remains and the one item the limit leaves
    }
}
