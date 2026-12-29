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
    /// The menu this opened last and its command: only it is replaced while open, by a newer prompt of the same command.
    /// </summary>
    (object? Drawn, string Command) _shown;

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
            if (player.Frontend.PendingConfirmation is not null || player.FaithfulScreens.OpenScreens.Count > 0) return;
            if (player.ContextMenuWindow.OpenMenu is { } open && (!ReferenceEquals(open, _shown.Drawn) || _shown.Command != menu.Command)) return;

            _prompted[menu.Command] = menu.Prompt;
            Show(menu);
            return;
        }
    }

    /// <summary>
    /// Puts away the menu this opened, for a window that opens over it; a menu the server asked to show comes back once that closes.
    /// </summary>
    internal void PutAway()
    {
        if (_shown.Drawn is null || !ReferenceEquals(player.ContextMenuWindow.OpenMenu, _shown.Drawn)) return;

        player.ContextMenuWindow.OpenMenu = null;
        _prompted.Remove(_shown.Command);
        _shown = default;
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
        List<(string Caption, Action Give)> rows = [.. menu.Options.Select(o => (ServerTexts.Of(o.Caption), (Action)(() => Choose(menu, o))))];
        player.ContextMenuWindow.OpenMenu = new(ServerTexts.Of(menu.Title), at, rows) { MinimumWidth = 520 };
        _shown = (player.ContextMenuWindow.OpenMenu, menu.Command);
    }

    /// <summary>
    /// Sends a row, after its question when it has one.
    /// </summary>
    void Choose(SeatMenu menu, SeatMenuOption option)
    {
        if (!option.Open) return;

        // the server may have changed the menu since it was drawn: a row it no longer offers would be dropped without a word, so show what there is now
        if (player.Viewer.Menus.FirstOrDefault(m => m.Command == menu.Command) is { } now && !now.Options.Contains(option))
        {
            Show(now);
            return;
        }

        void Send() => player.Say(new SeatMenuCommand(menu.Command, option.Id) { Tick = player.Session.CommandTick });
        if (option.Confirm.Length == 0) Send();
        else player.Confirm(ServerTexts.Of(menu.Title), ServerTexts.Of(option.Confirm), Send);
    }
}
