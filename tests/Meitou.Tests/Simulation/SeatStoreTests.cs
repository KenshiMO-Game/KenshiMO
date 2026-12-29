using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using SimWorld = Meitou.Simulation.World;

namespace Meitou.Tests.Simulation;

/// <summary>
/// The store a server's system runs for a player (docs/modding.md "Player stores").
/// </summary>
public class SeatStoreTests
{
    sealed class Handler : ISeatStoreHandler
    {
        public List<string> Told { get; } = [];

        void ISeatStoreHandler.Traded(SimWorld world, PlayerSeat seat, SeatStoreCommand c) => Told.Add($"{c.Action}:{c.Row}:{c.Count}:{c.Price}");
    }

    /// <summary>
    /// Only what an open row of the right list offers reaches the handler, and a sale never below the row's price.
    /// </summary>
    [Fact]
    public void Only_what_the_store_offers_is_told()
    {
        var db = SyntheticTown.Database(anatomy: true, items: true);
        var walk = new OpenGroundWalkability(SyntheticTown.Ground);
        var systems = SyntheticTown.Standard(SyntheticTown.Data(db), walk, StandardParts.All, new PopulationSettings { CheckEveryTicks = 1, FastZoneHopping = false });
        var handler = new Handler();
        using var world = new SimWorld(new WorldSettings { Seed = 5, Threads = 2 }, walk, [.. systems.Systems, handler]);
        systems.Population!.StartPlayer(world, NewGameStart.From(db.Find("40-t")!));
        world.RunTicks(2);
        var seat = ServerTown.JoinClan(world);

        void Say(SeatStoreAction action, long row, int count, int price, string store = "market")
        {
            ServerTown.Give(world, new SeatStoreCommand(store, action, row, count, price) { Tick = world.Tick, Seat = seat.Id });
            world.RunTicks(1);
        }

        Say(SeatStoreAction.Look, 0, 0, 0);
        Assert.Empty(handler.Told);

        seat.Store = new SeatStore("market", "Market", "", "", 500, 10, [new(1, "Bread", -1, 5, 100, "", true, null), new(2, "Shut", -1, 5, 100, "", false, null)],
            [new(3, "Plate", -1, 2, 135, "", true, null)], [new(4, "Mine", -1, 1, 50, "", true, null)]);
        Say(SeatStoreAction.Look, 0, 0, 0, "other");
        Say(SeatStoreAction.Buy, 1, 6, 0);
        Say(SeatStoreAction.Buy, 1, 0, 0);
        Say(SeatStoreAction.Buy, 1, -1, 0);
        Say(SeatStoreAction.Buy, 2, 1, 0);
        Say(SeatStoreAction.Buy, 3, 1, 200);
        Say(SeatStoreAction.Sell, 3, 1, 134);
        Say(SeatStoreAction.Sell, 3, 3, 200);
        Say(SeatStoreAction.TakeBack, 1, 1, 0);
        Say((SeatStoreAction)9, 1, 1, 0);
        Assert.Empty(handler.Told);

        Say(SeatStoreAction.Look, 0, 0, 0);
        Say(SeatStoreAction.Buy, 1, 5, 0);
        Say(SeatStoreAction.Sell, 3, 2, 135);
        Say(SeatStoreAction.Sell, 3, 1, 999_999);
        Say(SeatStoreAction.TakeBack, 4, 1, 0);
        Assert.Equal(["Look:0:0:0", "Buy:1:5:0", "Sell:3:2:135", "Sell:3:1:999999", "TakeBack:4:1:0"], handler.Told);
    }
}
