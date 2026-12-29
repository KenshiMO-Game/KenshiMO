namespace Meitou.Simulation.Player;

/// <summary>
/// One row of a <see cref="SeatMenu"/>: its id, the text the player reads, and the question asked before it is sent ("" sends it at once). A row that
/// is not <paramref name="Open"/> is only shown.
/// </summary>
public sealed record SeatMenuOption(string Id, string Caption, string Confirm, bool Open);

/// <summary>
/// A menu the server offers one player (<see cref="PlayerSeat.Menus"/>): opened by typing "/" and <paramref name="Command"/> in chat, and by itself each
/// time <paramref name="Prompt"/> becomes a new number above 0.
/// </summary>
public sealed record SeatMenu(string Command, string Title, IReadOnlyList<SeatMenuOption> Options, int Prompt);

/// <summary>
/// A player's choice in a menu the server offered it.
/// </summary>
public sealed record SeatMenuCommand(string Menu, string Option) : SimCommand;

/// <summary>
/// A system told what the players choose in their menus (docs/modding.md "Player menus"), serially in the population's input phase. Only an open row of
/// a menu the seat has now is told, so a client cannot choose what it was not offered. A throw disables the handler for that world and the fault enters
/// the state hash. Engine API of the KenshiMO fork, not in the original.
/// </summary>
public interface ISeatMenuHandler : ITickSystem
{
    /// <summary>
    /// <paramref name="seat"/> chose <paramref name="option"/> of the menu <paramref name="menu"/>; menus of other systems are told too.
    /// </summary>
    void Chosen(World world, PlayerSeat seat, string menu, string option);
}

/// <summary>
/// The world's menu handlers (<see cref="ISeatMenuHandler"/>).
/// </summary>
sealed class SeatMenuHandlers : IHookHolder
{
    /// <summary>
    /// The registered handlers, each disabled for this world once it fails.
    /// </summary>
    readonly SerialHooks<ISeatMenuHandler> _hooks = new(0x534D454E, "seat menu handler");

    /// <summary>
    /// Registers <paramref name="system"/> when it is a handler.
    /// </summary>
    public void Register(ITickSystem system, int systemIndex) => _hooks.Register(system, systemIndex);

    /// <summary>
    /// Adds the disabled handlers to the world's state hash.
    /// </summary>
    public void HashFaults(ref StateHasher hash) => _hooks.HashFaults(ref hash);

    /// <summary>
    /// Tells the handlers a choice the seat may make; anything else is dropped.
    /// </summary>
    internal void Apply(World world, SeatMenuCommand command)
    {
        if (world.Players.SeatOf(command) is not { Away: false, Faction.Exists: true } seat) return;
        if (seat.Menus.FirstOrDefault(m => m.Command == command.Menu)?.Options.Any(o => o.Open && o.Id == command.Option) != true) return;

        for (int i = 0; i < _hooks.Count; i++)
        {
            if (!_hooks.Enabled(i)) continue;

            try
            {
                _hooks[i].Chosen(world, seat, command.Menu, command.Option);
            }
            catch (Exception e)
            {
                _hooks.Threw(i, e);
            }
        }
    }
}
