namespace Meitou.Simulation.Player;

/// <summary>
/// One line of a <see cref="SeatStore"/>: its id, the item's shown name and grade, the units, the price of one (for goods the player may put up, the
/// least it may ask), a remark, and whether the player may act on it now.
/// </summary>
public sealed record SeatStoreRow(long Id, string Name, sbyte Grade, int Count, int Price, string Note, bool Open, InventoryItemView? Item)
{
    /// <summary>
    /// A word for its kind, before the name on a board ("" none).
    /// </summary>
    public string Kind { get; init; } = "";

    /// <summary>
    /// What a player reads before acting on it, on a board ("" nothing more).
    /// </summary>
    public string About { get; init; } = "";

    /// <summary>
    /// What acting on it does, on the button ("" the list's usual).
    /// </summary>
    public string Button { get; init; } = "";
}

/// <summary>
/// A store the server runs for one player (<see cref="PlayerSeat.Store"/>), shown in the overview's Market tab and by "/" and
/// <paramref name="Command"/> in chat: what the player may buy, what it carries and may put up at a price it writes, and what it has up. A system fills
/// the rows only while the player looks (<see cref="SeatStoreAction.Look"/>). <paramref name="Closed"/> says why nothing can be traded now ("" open),
/// <paramref name="Reply"/> what came of the player's last action,
/// <paramref name="FeeBasisPoints"/> what the store keeps of a sale and <paramref name="Free"/> how many more sales the player may put up.
/// As the player's board (<see cref="PlayerSeat.Board"/>) it lists jobs: <paramref name="Goods"/> pay the player, <paramref name="Carried"/> is what it
/// may ask others for, paying at once, and <paramref name="Mine"/> what it has taken or asked for.
/// </summary>
public sealed record SeatStore(string Command, string Title, string Closed, string Reply, int FeeBasisPoints, int Free, IReadOnlyList<SeatStoreRow> Goods,
    IReadOnlyList<SeatStoreRow> Carried, IReadOnlyList<SeatStoreRow> Mine);

/// <summary>
/// What a player does in a store.
/// </summary>
public enum SeatStoreAction : byte
{
    /// <summary>
    /// Has the store open: sent again every few seconds while it is.
    /// </summary>
    Look,

    /// <summary>
    /// Buys units of a row of <see cref="SeatStore.Goods"/>.
    /// </summary>
    Buy,

    /// <summary>
    /// Puts up units of a row of <see cref="SeatStore.Carried"/>, each at the command's price.
    /// </summary>
    Sell,

    /// <summary>
    /// Takes back units of a row of <see cref="SeatStore.Mine"/>.
    /// </summary>
    TakeBack,
}

/// <summary>
/// A player's action in a store the server offered it.
/// </summary>
public sealed record SeatStoreCommand(string Store, SeatStoreAction Action, long Row, int Count, int Price) : SimCommand;

/// <summary>
/// A system that runs stores (docs/modding.md "Player stores"), told serially in the population's input phase what players do in them. Only an action
/// on an open row the seat has now is told, with a count the row has and, for a sale, at least the row's price; everything else is refused with a
/// message. A throw disables the handler for that world and the fault enters the state hash. Engine API of the KenshiMO fork, not in the original.
/// </summary>
public interface ISeatStoreHandler : ITickSystem
{
    /// <summary>
    /// <paramref name="seat"/> gave <paramref name="command"/>; stores of other systems are told too.
    /// </summary>
    void Traded(World world, PlayerSeat seat, SeatStoreCommand command);
}

/// <summary>
/// The world's store handlers (<see cref="ISeatStoreHandler"/>).
/// </summary>
sealed class SeatStoreHandlers : IHookHolder
{
    /// <summary>
    /// The registered handlers, each disabled for this world once it fails.
    /// </summary>
    readonly SerialHooks<ISeatStoreHandler> _hooks = new(0x5353544F, "seat store handler");

    /// <summary>
    /// Registers <paramref name="system"/> when it is a handler.
    /// </summary>
    public void Register(ITickSystem system, int systemIndex) => _hooks.Register(system, systemIndex);

    /// <summary>
    /// Adds the disabled handlers to the world's state hash.
    /// </summary>
    public void HashFaults(ref StateHasher hash) => _hooks.HashFaults(ref hash);

    /// <summary>
    /// Tells the handlers an action the seat may take.
    /// </summary>
    internal void Apply(World world, SeatStoreCommand command)
    {
        if (world.Players.SeatOf(command) is not { Away: false, Faction.Exists: true } seat) return;
        if ((seat.Store?.Command == command.Store ? seat.Store : seat.Board) is not { } store || store.Command != command.Store) return;
        if (command.Action != SeatStoreAction.Look && !Offered(store, command))
        {
            world.Post(seat.Faction, Loc.Tr("The offer is no longer open."));
            return;
        }

        for (int i = 0; i < _hooks.Count; i++)
        {
            if (!_hooks.Enabled(i)) continue;

            try
            {
                _hooks[i].Traded(world, seat, command);
            }
            catch (Exception e)
            {
                _hooks.Threw(i, e);
            }
        }
    }

    /// <summary>
    /// Whether the store offers what the command asks.
    /// </summary>
    static bool Offered(SeatStore store, SeatStoreCommand command)
    {
        var rows = command.Action switch
        {
            SeatStoreAction.Buy => store.Goods,
            SeatStoreAction.Sell => store.Carried,
            SeatStoreAction.TakeBack => store.Mine,
            _ => [],
        };
        return rows.FirstOrDefault(r => r.Id == command.Row) is { Open: true } row && command.Count >= 1 && command.Count <= row.Count
            && (command.Action != SeatStoreAction.Sell || command.Price >= Math.Max(1, row.Price));
    }
}
