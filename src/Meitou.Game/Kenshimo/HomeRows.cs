using Meitou.Game.Host.Input;
using Meitou.Game.Settings;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// The settings rows left out: those of Meitou's feedback service always, and on the home server, for a player who is not its admin, the ones that do
/// nothing there or that the server decides, which would only show greyed (<see cref="HostRuledRows"/>).
/// </summary>
static class HomeRows
{
    /// <summary>
    /// The rows about Meitou's own feedback service, which KenshiMO does not use: its reports would go to people who did not make it.
    /// </summary>
    static readonly HashSet<string> Feedback = ["Feedback button", "Check my feedback for activity"];

    /// <summary>
    /// The row of the menu a guest is not offered (<see cref="PlayerInterface.DevToolsOffered"/>).
    /// </summary>
    const string DebugMenu = "Debug menu";

    /// <summary>
    /// The rows that do nothing for a guest though the game does not grey them: the clock's and the saves', and a rule of the world.
    /// </summary>
    static readonly HashSet<string> Idle =
    [
        "Fast speed", "Fastest speed", "Pause after loading", "Pause while loading", "Load button", "Town guards protect resident shops",
    ];

    /// <summary>
    /// The keys that do nothing for a guest: the time is the server's, and so are its saves.
    /// </summary>
    static readonly HashSet<InputAction> IdleKeys =
    [
        InputAction.Pause, InputAction.TimeFaster, InputAction.TimeSlower, InputAction.Speed1, InputAction.Speed2, InputAction.Speed3,
        InputAction.QuickSave, InputAction.QuickLoad,
    ];

    /// <summary>
    /// The keys of the menus a guest is not offered.
    /// </summary>
    static readonly HashSet<InputAction> DevKeys = [InputAction.ToggleDebugMenu, InputAction.ToggleConsole];

    /// <summary>
    /// Takes the rows <paramref name="player"/> has no use for now out of <paramref name="rows"/>, a page's; a switch for all of them left alone goes
    /// too.
    /// </summary>
    internal static void Trim(List<SettingsMenu.Entry> rows, PlayerInterface player)
    {
        if (player.Home is null) return;

        int cut = rows.RemoveAll(row => Feedback.Contains(row.Label));
        if (player.HomeGuest) cut += rows.RemoveAll(row => Useless(row, player));
        if (cut > 0 && rows is [{ Raw: null, Binding: null, Run: null, Toggle: null, Slider: null }]) rows.Clear();
    }

    /// <summary>
    /// Whether <paramref name="row"/> is one a guest can do nothing with.
    /// </summary>
    static bool Useless(SettingsMenu.Entry row, PlayerInterface player)
    {
        if (Idle.Contains(row.Label) || (row.Locked && row.Tag == HostRuledRows.Tag)) return true;
        if (row.Binding is { } key && (IdleKeys.Contains(key) || (DevKeys.Contains(key) && !player.DevToolsOffered))) return true;

        return row.Label == DebugMenu && !player.DevToolsOffered;
    }
}
