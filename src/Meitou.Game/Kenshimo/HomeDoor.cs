using System.Net.Http.Json;
using System.Text.Json;
using Meitou.Game.Host;
using Meitou.Game.Host.Steamworks;
using Meitou.Localisation;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// What the home server's site says of the way in.
/// </summary>
/// <param name="Steam">The server's Steam id and virtual port (<see cref="ServerDoor.Address"/>); null while the server is closed.</param>
/// <param name="Protocolo">The protocol the server speaks.</param>
/// <param name="Plazas">The players it seats; 0 for no limit.</param>
/// <param name="Jugando">The players on it.</param>
sealed record HomeDoorAnswer(string? Steam, int Protocolo, int Plazas, int Jugando);

/// <summary>
/// The way to a home server reached over the Steam network. Steam gives the server another id each time it starts, so <c>kenshimo.json</c> names a page of
/// its site instead, asked before every join: <c>--connect https://…</c> joins by it too.
/// </summary>
static class HomeDoor
{
    /// <summary>
    /// Asks the site. Its answer is a line: a longer one is no answer, nor is a page it sends to.
    /// </summary>
    static readonly HttpClient Http = MakeClient();

    /// <summary>
    /// Whether <paramref name="server"/> is a page to ask, not a server's address: over https, or on this machine.
    /// </summary>
    public static bool Is(string? server) =>
        Uri.TryCreate(server, UriKind.Absolute, out var page)
        && (page.Scheme == Uri.UriSchemeHttps || page.Scheme == Uri.UriSchemeHttp && page.IsLoopback);

    /// <summary>
    /// What <paramref name="page"/> answers; null when it does not, or its answer names no game server of Steam.
    /// </summary>
    public static async Task<HomeDoorAnswer?> AskAsync(string page)
    {
        try
        {
            var answer = await Http.GetFromJsonAsync<HomeDoorAnswer>(page, JsonSerializerOptions.Web).ConfigureAwait(false);
            return answer is { Steam: { } steam } && !IsGameServer(steam) ? null : answer;
        }
        catch (Exception e) when (e is HttpRequestException or TaskCanceledException or JsonException or NotSupportedException)
        {
            Console.WriteLine($"kenshimo  {page}: {e.Message}");
            return null;
        }
    }

    /// <summary>
    /// Turns a join by a page (<see cref="GameOptions.Connect"/>) into one of the Steam address it answers with, keeping the page
    /// (<see cref="GameOptions.HomeDoor"/>); why not when there is none. Blocks while the page answers.
    /// </summary>
    public static string? Resolve(GameOptions game)
    {
        string page = game.Connect!;
        if (AskAsync(page).GetAwaiter().GetResult() is not { } answer)
            return Loc.Tr("Could not find out where the server is. Check your connection and try again.");
        if (answer.Steam is not { } steam) return Loc.Tr("The server is closed now. Try again later.");

        (game.HomeDoor, game.Connect, game.Transport) = (page, steam, SteamTransports.Name);
        return null;
    }

    /// <summary>
    /// Whether <paramref name="address"/> is a Steam id of a game server, never a person's, with its port.
    /// </summary>
    static bool IsGameServer(string address)
    {
        const int gameServer = 3, anonymousGameServer = 4;
        return SteamTransports.TryParse(address, out ulong id, out _) && (id >> 52 & 0xF) is gameServer or anonymousGameServer;
    }

    /// <summary>
    /// A client that follows no redirect and waits little.
    /// </summary>
    static HttpClient MakeClient()
    {
        var client = new HttpClient(new SocketsHttpHandler { AllowAutoRedirect = false })
        {
            Timeout = TimeSpan.FromSeconds(6),
            MaxResponseContentBufferSize = 4096,
        };
        client.DefaultRequestHeaders.UserAgent.ParseAdd("KenshiMO");
        return client;
    }
}
