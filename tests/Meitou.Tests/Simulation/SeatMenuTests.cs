using Meitou.Data.Gameplay;
using Meitou.Simulation;
using Meitou.Simulation.Player;
using Meitou.Simulation.Population;
using Meitou.Simulation.Replication;
using SimWorld = Meitou.Simulation.World;

namespace Meitou.Tests.Simulation;

/// <summary>
/// Menus a server's systems offer a player (docs/modding.md "Player menus").
/// </summary>
public class SeatMenuTests
{
    sealed class Handler(bool throws) : ISeatMenuHandler
    {
        public List<string> Chosen { get; } = [];

        void ISeatMenuHandler.Chosen(SimWorld world, PlayerSeat seat, string menu, string option)
        {
            Chosen.Add($"{seat.Id}:{menu}:{option}");
            if (throws) throw new InvalidOperationException("test");
        }
    }

    static (SimWorld World, PlayerSeat Seat, Handler Handler) Joined(bool throws = false)
    {
        var db = SyntheticTown.Database(anatomy: true, items: true);
        var walk = new OpenGroundWalkability(SyntheticTown.Ground);
        var systems = SyntheticTown.Standard(SyntheticTown.Data(db), walk, StandardParts.All, new PopulationSettings { CheckEveryTicks = 1, FastZoneHopping = false });
        var handler = new Handler(throws);
        var world = new SimWorld(new WorldSettings { Seed = 5, Threads = 2 }, walk, [.. systems.Systems, handler]);
        systems.Population!.StartPlayer(world, NewGameStart.From(db.Find("40-t")!));
        world.RunTicks(2);
        var seat = ServerTown.JoinClan(world);
        seat.Menus = [new SeatMenu("trades", "Trades", [new("a", "A", "", true), new("b", "B", "", false)], 1)];

        return (world, seat, handler);
    }

    static void Choose(SimWorld world, int seat, string menu, string option)
    {
        ServerTown.Give(world, new SeatMenuCommand(menu, option) { Tick = world.Tick, Seat = seat });
        world.RunTicks(1);
    }

    /// <summary>
    /// Only an open row of a menu the seat has reaches the handler.
    /// </summary>
    [Fact]
    public void Only_what_was_offered_can_be_chosen()
    {
        var (world, seat, handler) = Joined();
        using (world)
        {
            Choose(world, seat.Id, "trades", "b");
            Choose(world, seat.Id, "trades", "c");
            Choose(world, seat.Id, "other", "a");
            Choose(world, world.Players.Seats[0].Id, "trades", "a");
            Assert.Empty(handler.Chosen);
            Choose(world, seat.Id, "trades", "a");
            Assert.Equal([$"{seat.Id}:trades:a"], handler.Chosen);
        }
    }

    /// <summary>
    /// A handler that throws is not told again.
    /// </summary>
    [Fact]
    public void A_throwing_handler_is_disabled()
    {
        var (world, seat, handler) = Joined(throws: true);
        using (world)
        {
            Choose(world, seat.Id, "trades", "a");
            Choose(world, seat.Id, "trades", "a");
            Assert.Single(handler.Chosen);
        }
    }
}
