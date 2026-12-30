namespace Meitou.Game.Host;

/// <summary>
/// Where players reach this server over the Steam network (<c>--listen-steam</c>), for a mod that tells them. The address changes each time the server
/// starts, and may change while it runs.
/// </summary>
/// <param name="Address">The server's Steam id and virtual port, <c>&lt;steamid64&gt;:&lt;port&gt;</c>.</param>
/// <param name="Protocol">The protocol it speaks: a client of another one is refused.</param>
/// <param name="MaxPlayers">The players it seats; 0 for no limit.</param>
public sealed record ServerDoor(string Address, int Protocol, int MaxPlayers)
{
    /// <summary>
    /// <see cref="Open"/>, written by the Steam thread.
    /// </summary>
    static volatile ServerDoor? s_open;

    /// <summary>
    /// The door while players can come in by it; null without <c>--listen-steam</c> and while Steam does not have the server signed in.
    /// </summary>
    public static ServerDoor? Open
    {
        get => s_open;
        internal set => s_open = value;
    }
}
