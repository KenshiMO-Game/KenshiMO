using Meitou.Simulation.Player;

namespace Meitou.Game.Multiplayer;

/// <summary>
/// Shows the menus the server offers this player (<see cref="SeatMenu"/>) as a context menu, in both HUD styles.
/// </summary>
sealed class SeatMenuWindow(PlayerInterface player)
{
    /// <summary>
    /// The last prompt shown of each menu.
    /// </summary>
    readonly Dictionary<string, int> _prompted = new(StringComparer.Ordinal);

    /// <summary>
    /// Opens a menu the server asks to show, once the player's character is made and nothing else is open.
    /// </summary>
    internal void Poll()
    {
        var viewer = player.Viewer;
        if (viewer.InCreation || !viewer.Starter.IsNone || viewer.CreationMembers.Count > 0 || !viewer.Exists) return;
        foreach (var menu in viewer.Menus)
        {
            if (menu.Prompt <= 0 || _prompted.GetValueOrDefault(menu.Command) == menu.Prompt) continue;
            if (player.ContextMenuWindow.OpenMenu is not null || player.Frontend.PendingConfirmation is not null) return;

            _prompted[menu.Command] = menu.Prompt;
            Show(menu);
            return;
        }
    }

    /// <summary>
    /// Opens the menu of a chat command ("/" and its name); false when the server offers none by that name.
    /// </summary>
    internal bool Open(string command)
    {
        if (player.Viewer.Menus.FirstOrDefault(m => command == "/" + m.Command) is not { } menu) return false;

        Show(menu);
        return true;
    }

    /// <summary>
    /// The menu in the middle of the screen, away from chat.
    /// </summary>
    void Show(SeatMenu menu)
    {
        var at = new System.Numerics.Vector2(Math.Max(0, player.Width / 2 - 260), player.Height / 4);
        List<(string Caption, Action Give)> rows = [.. menu.Options.Select(o => (o.Caption, (Action)(() => Choose(menu, o))))];
        player.ContextMenuWindow.OpenMenu = new(menu.Title, at, rows) { MinimumWidth = 520 };
    }

    /// <summary>
    /// Sends a row, after its question when it has one.
    /// </summary>
    void Choose(SeatMenu menu, SeatMenuOption option)
    {
        if (!option.Open) return;

        void Send() => player.Say(new SeatMenuCommand(menu.Command, option.Id) { Tick = player.Session.CommandTick });
        if (option.Confirm.Length == 0) Send();
        else player.Confirm(menu.Title, option.Confirm, Send);
    }
}
