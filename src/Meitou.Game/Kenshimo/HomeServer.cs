using System.Diagnostics;
using System.Net;
using System.Net.Sockets;
using System.Numerics;
using Meitou.Data.Gameplay;
using Meitou.Game.Multiplayer;
using Meitou.Game.Ui;
using Meitou.Localisation;
using Meitou.Online;
using Meitou.Simulation.Player;
using Meitou.Simulation.Replication.Protocol;
using Meitou.Simulation.Replication.Transport;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// What the title knows of the home server.
/// </summary>
enum HomeState
{
    /// <summary>
    /// It was not asked yet.
    /// </summary>
    Asking,

    /// <summary>
    /// It answers and has room.
    /// </summary>
    Online,

    /// <summary>
    /// It answers and seats as many players as it can: joining waits in its queue.
    /// </summary>
    Full,

    /// <summary>
    /// It does not answer.
    /// </summary>
    Offline,

    /// <summary>
    /// It answers with another protocol: it would refuse this game.
    /// </summary>
    OtherVersion,
}

/// <summary>
/// Where the player left their character on the home server, for the title.
/// </summary>
/// <param name="Server">The server's address then.</param>
/// <param name="Player">The player's name then.</param>
/// <param name="Character">The character's name.</param>
/// <param name="Squad">How many characters the player had alive.</param>
/// <param name="X">Where the character was, east.</param>
/// <param name="Z">Where the character was, south.</param>
/// <param name="Place">The town, or the region outside of one, as shown.</param>
/// <param name="Outside">The character was outside of every town: the player comes back there, not to a town.</param>
sealed record HomeVisit(string Server, string Player, string Character, int Squad, float X, float Z, string Place, bool Outside = false);

/// <summary>
/// The one server this client plays on (<see cref="HomeFile"/>): its state for the title, the way in from the title's main button and where the player
/// left off. A join asks the player's name once, and its failure or password prompt shows over the title, without the Multiplayer window.
/// </summary>
sealed class HomeServer(PlayerInterface player, HomeFile file)
{
    #region State

    /// <summary>
    /// How often the title asks the server, and how long and how many times each question waits.
    /// </summary>
    static readonly TimeSpan AskEvery = TimeSpan.FromSeconds(5), AnswerWait = TimeSpan.FromSeconds(1.5);

    /// <summary>
    /// How often the title asks a server's page (<see cref="HomeDoor"/>), which the server renews once a minute.
    /// </summary>
    static readonly TimeSpan AskPageEvery = TimeSpan.FromSeconds(20);

    /// <inheritdoc cref="AskEvery"/>
    const int Questions = 2;

    /// <summary>
    /// The question under way, and when it was asked.
    /// </summary>
    (Task<ServerInfo?> Answer, long At)? _question;

    /// <summary>
    /// Whether this stay on the server was remembered since the title closed.
    /// </summary>
    bool _remembered;

    /// <summary>
    /// The configured server, towns and roads.
    /// </summary>
    internal HomeFile File => file;

    /// <summary>
    /// The game's new versions.
    /// </summary>
    internal HomeUpdates Updates { get; } = new(file.Updates);

    /// <summary>
    /// What the server said of itself last; null while it does not answer.
    /// </summary>
    internal ServerInfo? Info { get; private set; }

    /// <summary>
    /// What the title shows of it.
    /// </summary>
    internal HomeState State { get; private set; }

    /// <summary>
    /// The town a new player chose on the title's map; the character editor opens with it.
    /// </summary>
    internal HomeTown? StartTown { get; set; } = file.Towns?.LastOrDefault(t => t.Start);

    /// <summary>
    /// The last place kept, whoever's it is (<see cref="LastVisit"/>); restored and kept by the host.
    /// </summary>
    internal HomeVisit? Visit { get; set; }

    /// <summary>
    /// Writes <see cref="Visit"/> to the player's config (set by the host of the game).
    /// </summary>
    internal Action<HomeVisit?>? KeepVisit { get; set; }

    /// <summary>
    /// Where this player left off on this server; null for one who has no character there yet.
    /// </summary>
    internal HomeVisit? LastVisit =>
        Visit is { } v && v.Server == file.Server && v.Player == player.MultiplayerDialog.PlayerId ? v : null;

    /// <summary>
    /// Whether a join is under way.
    /// </summary>
    internal bool Joining => player.MultiplayerDialog.Joins?.Connecting == true;

    #endregion

    #region Frame

    /// <summary>
    /// Once a frame: on the title, asks the server in turn and shows how a join ended; on the server, remembers the character once.
    /// </summary>
    internal void Poll()
    {
        if (!player.TitleOpen)
        {
            if (!_remembered && Remember()) _remembered = true;
            return;
        }

        _remembered = false;
        Updates.Poll();
        TakeAnswer();
        TakeJoinResult();
    }

    /// <summary>
    /// Takes the server's answer and asks again when it is time.
    /// </summary>
    void TakeAnswer()
    {
        if (_question is not { } question)
        {
            _question = (Task.Run(Ask), Stopwatch.GetTimestamp());
            return;
        }

        if (!question.Answer.IsCompleted) return;

        Info = question.Answer.Result;
        var before = State;
        State = StateOf(Info);
        if (State == HomeState.OtherVersion && before != State) Updates.AskAgain();
        if (Stopwatch.GetElapsedTime(question.At) >= (HomeDoor.Is(file.Server) ? AskPageEvery : AskEvery)) _question = null;
    }

    /// <summary>
    /// The state <paramref name="info"/> tells.
    /// </summary>
    static HomeState StateOf(ServerInfo? info) => info switch
    {
        null => HomeState.Offline,
        _ when info.Protocol != HubProtocol.Version => HomeState.OtherVersion,
        _ when info.MaxPlayers > 0 && info.Players >= info.MaxPlayers => HomeState.Full,
        _ => HomeState.Online,
    };

    /// <summary>
    /// The server's own answer, on a worker; null when none came or the address does not resolve.
    /// </summary>
    async Task<ServerInfo?> Ask()
    {
        if (HomeDoor.Is(file.Server)) return InfoOf(await HomeDoor.AskAsync(file.Server!).ConfigureAwait(false));
        if (!JoinInput.TryParse(file.Server, out var request)) return null;
        if (!TransportAddress.TryParse(request.Display, TransportKind.Udp, out var address)) return null;

        try
        {
            var found = await Dns.GetHostAddressesAsync(address.Host).ConfigureAwait(false);
            var ip = found.FirstOrDefault(a => a.AddressFamily == AddressFamily.InterNetwork) ?? found.FirstOrDefault();
            if (ip is null) return null;

            var answer = await ServerPing.AskAsync(new(ip, address.Port), AnswerWait, Questions).ConfigureAwait(false);
            return answer?.Info;
        }
        catch (Exception e) when (e is SocketException or ArgumentException)
        {
            return null;
        }
    }

    /// <summary>
    /// What the server's page says, as the server itself would; null while it is closed.
    /// </summary>
    static ServerInfo? InfoOf(HomeDoorAnswer? answer) =>
        answer is { Steam: not null } ? new("KenshiMO", "", answer.Protocolo, "", answer.Jugando, answer.Plazas, "", 0) : null;

    /// <summary>
    /// Shows a password prompt or the reason a join failed, over the title.
    /// </summary>
    void TakeJoinResult()
    {
        var dialog = player.MultiplayerDialog;
        if (dialog.IsOpen || player.Frontend.PendingConfirmation is not null || dialog.Joins is not { } joins) return;

        if (joins.TakePasswordPrompt() is var (request, name, wrong)) dialog.OpenPasswordPrompt(request, name, wrong);
        else if (joins.TakeFailure() is { } failure)
        {
            player.PlainMessageBox("KenshiMO", failure);
            _question = null;
        }
        else return;

        player.UpdateMenuPause();
    }

    #endregion

    #region Join

    /// <summary>
    /// The title's main button: enters the server, gives up a join under way, or opens the new version once it is here.
    /// </summary>
    internal void Enter()
    {
        if (Joining)
        {
            player.MultiplayerDialog.Joins?.Cancel();
            return;
        }

        if (Updates.Stage != UpdateStage.None)
        {
            Update();
            return;
        }

        if (!TryRequest(out var request))
        {
            player.PlainMessageBox("KenshiMO", Loc.Tr("That is not an address. Use host:port, an invite link or a +connect text."));
            return;
        }

        var dialog = player.MultiplayerDialog;
        dialog.WithUsername(() => dialog.Joins?.Start(request, dialog.PlayerId));
    }

    /// <summary>
    /// Closes the game for its new version, which then opens; nothing while that is still on its way.
    /// </summary>
    void Update()
    {
        if (Updates.Stage != UpdateStage.Ready) return;

        Updates.ApplyOnExit();
        player.RaiseScreenAction(new("menu", "ExitGameButton", "exit"));
    }

    /// <summary>
    /// The server turned the game away for its version: says so, and looks for the new one.
    /// </summary>
    internal void TurnedAwayForVersion()
    {
        Updates.AskAgain();
        player.PlainMessageBox("KenshiMO", HomeInstall.Installed
            ? Loc.Tr("The server runs another version of KenshiMO. Yours updates by itself: wait a moment on the title screen.")
            : Loc.Tr("The server runs another version of KenshiMO. Download the new one to play."));
    }

    /// <summary>
    /// Whether <paramref name="request"/> leads to the home server.
    /// </summary>
    internal bool Is(JoinRequest request) =>
        TryRequest(out var home) && string.Equals(home.Display, request.Display, StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// The join that leads to the home server: by its page, or straight to its address.
    /// </summary>
    bool TryRequest(out JoinRequest request)
    {
        if (!HomeDoor.Is(file.Server)) return JoinInput.TryParse(file.Server, out request);

        request = new(["--connect", file.Server!], "KenshiMO");
        return true;
    }

    #endregion

    #region Last place

    /// <summary>
    /// What the loading screen says on the way in: the place <paramref name="at"/> the player's character is, or for a player who has still to make one
    /// (<paramref name="newcomer"/>: the server already has the body, waiting for its look) the town chosen on the map.
    /// </summary>
    internal LoadingGoal Goal(Vector3? at, bool newcomer)
    {
        string? Place() => at is { } place ? PlaceName(place) : null;

        return newcomer
            ? new(Loc.Tr("Starting in"), () => StartTown?.Name ?? Place(), Home: true)
            : new(Loc.Tr("Returning to"), Place, Home: true);
    }

    /// <summary>
    /// The town <paramref name="at"/> is in, known to the player or not, else its region; "" for neither.
    /// </summary>
    internal string PlaceName(Vector3 at) => TownName(at, _ => true) ?? RegionName(at);

    /// <summary>
    /// Keeps where the player's character is on the server now; false when there is none to keep.
    /// </summary>
    internal bool Remember()
    {
        if (player.HostMenu.Connection is null || player.CharacterEditor.EditorOpen || !player.HasCharacter) return false;

        var alive = player.Session.CurrentSnapshot.Characters.Where(c => player.IsViewers(c) && c.Body is not { Dead: true }).ToList();
        if (Title.TitleSpots.LastPlace(player) is not { } at || alive.Count == 0) return false;

        var lead = alive.MinBy(c => Vector3.DistanceSquared(c.Position, at))!;
        var known = player.Session.CurrentSnapshot.Towns;
        string? town = TownName(at, i => i < known.Count && (known[i] & TownKnowledge.Discovered) != 0);
        Keep(new(file.Server ?? "", player.MultiplayerDialog.PlayerId, lead.Name, alive.Count, at.X, at.Z, town ?? RegionName(at), town is null));
        return true;
    }

    /// <summary>
    /// Forgets the place kept: the player is making a new character, whose place is kept once made.
    /// </summary>
    internal void Forget()
    {
        _remembered = false;
        Keep(null);
    }

    /// <summary>
    /// Takes <paramref name="visit"/> and has the host write it.
    /// </summary>
    void Keep(HomeVisit? visit)
    {
        if (Visit == visit) return;

        Visit = visit;
        KeepVisit?.Invoke(visit);
    }

    /// <summary>
    /// The town <paramref name="at"/> is in, by its name on the title's map when it is there; null outside of every town <paramref name="counts"/>
    /// takes by its number.
    /// </summary>
    string? TownName(Vector3 at, Func<int, bool> counts)
    {
        var site = (player.WorldMap.MapTowns?.Invoke() ?? [])
            .Where((t, i) => counts(i) && IsTown(t.Town.Type))
            .Where(t => Distance(t.Position, at) <= t.Town.Radius)
            .MinBy(t => Distance(t.Position, at));
        if (site is null) return null;

        var drawn = file.Towns?.FirstOrDefault(t => Distance(new(t.X, 0, t.Z), site.Position) <= site.Town.Radius);
        return drawn?.Name ?? ShownText.Record(site.Town.Id, site.Town.Name);
    }

    /// <summary>
    /// Whether people live in a place of <paramref name="type"/>: not a nest, nor a marker the map does not show.
    /// </summary>
    static bool IsTown(TownType type) => type is not (TownType.Nest or TownType.NestMarker or TownType.Null);

    /// <summary>
    /// The region at <paramref name="at"/> as shown; "" for none.
    /// </summary>
    string RegionName(Vector3 at) =>
        player.BiomeBanner.RegionAt?.Invoke(at.X, at.Z) is { Name: not "NONE" } here ? ShownText.Record(here.Id, here.Name) : "";

    /// <summary>
    /// How far <paramref name="a"/> is from <paramref name="b"/> on the map.
    /// </summary>
    static float Distance(Vector3 a, Vector3 b) => Vector2.Distance(new(a.X, a.Z), new(b.X, b.Z));

    #endregion
}
