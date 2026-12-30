using Meitou.Data.Ui;
using Meitou.Simulation;

namespace Meitou.Game.Ui;

/// <summary>
/// When the overview has a Contracts tab, in the Meitou UI only: the board the server runs for the player
/// (<see cref="Simulation.Player.PlayerSeat.Board"/>). KenshiMO fork only.
/// </summary>
static class ContractsTab
{
    /// <summary>
    /// The Contracts tab's index in the overview's tabs: immediately after <see cref="PlotsTab.Index"/>.
    /// </summary>
    internal const int Index = PlotsTab.Index + 1;

    /// <summary>
    /// Whether the overview shows the tab: the server runs a board, and the window is one that can draw it.
    /// </summary>
    internal static bool Available(PlayerInterface player) =>
        player.UiMode == UiMode.Meitou && player.Session.CurrentSnapshot is { Viewer.Board: not null } snapshot && ClanTab.Available(snapshot);

    /// <summary>
    /// Opens the overview on the board; false when <paramref name="command"/> is not its chat command or there is no tab to show.
    /// </summary>
    internal static bool Open(PlayerInterface player, string command)
    {
        if (player.Viewer.Board is not { } board || command != "/" + board.Command || !Available(player)) return false;

        player.Chat.Menus.PutAway();
        player.FaithfulScreens.SetTab("overview", "TabsMain", Index);
        player.FaithfulScreens.Open("overview");
        return true;
    }

    /// <summary>
    /// Selects the Faction tab when the Contracts tab is selected but no longer available.
    /// </summary>
    internal static void KeepSelection(PlayerInterface player)
    {
        if (player.FaithfulScreens.GetTab("overview", "TabsMain") != Index || Available(player)) return;

        player.FaithfulScreens.SetTab("overview", "TabsMain", FactionWindow.FactionTab);
    }
}
