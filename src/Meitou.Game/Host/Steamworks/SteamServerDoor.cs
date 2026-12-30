using System.Globalization;
using System.Runtime.InteropServices;
using Meitou.Simulation.Replication.Protocol;
using Meitou.Simulation.Replication.Transport;
using Meitou.Steam;

namespace Meitou.Game.Host.Steamworks;

/// <summary>
/// The door of a dedicated server on the Steam network (<c>--listen-steam</c>, docs/replication.md "## Steam"): the server signs in as an anonymous game
/// server of Kenshi, with no account and no Steam open, and takes the connections made to its virtual port. It needs only the Steam client's library.
/// Steam gives the server an id at each sign-in; <see cref="ServerDoor.Open"/> has the current one. Without Steam the server runs on, the library keeps
/// trying, and the door opens when it gets in.
/// </summary>
sealed unsafe class SteamServerDoor : IListener
{
    #region Start

    /// <summary>
    /// The versions of <c>ISteamGameServer</c> tried, newest first (the slots used are the same in all of them).
    /// </summary>
    static readonly string[] ServerVersions = ["SteamGameServer015", "SteamGameServer014"];

    /// <summary>
    /// <c>k_EAccountTypeGameServer</c>, for <c>CreateLocalUser</c>.
    /// </summary>
    const int GameServerAccount = 3;

    /// <summary>
    /// <c>STEAMGAMESERVER_QUERY_PORT_SHARED</c>: the library opens no port for the server browser's questions.
    /// </summary>
    const ushort NoQueryPort = 0xFFFF;

    /// <summary>
    /// The Steam client's library.
    /// </summary>
    readonly nint _library;

    /// <summary>
    /// The library's <c>ISteamClient</c>.
    /// </summary>
    readonly SteamInterface _client;

    /// <summary>
    /// <c>ISteamGameServer</c>.
    /// </summary>
    readonly SteamInterface _server;

    /// <summary>
    /// The server's pipe and user on <see cref="_client"/>.
    /// </summary>
    readonly int _pipe, _user;

    /// <summary>
    /// The virtual port players connect to.
    /// </summary>
    readonly int _port;

    /// <summary>
    /// The players the server seats; 0 for no limit.
    /// </summary>
    readonly int _maxPlayers;

    /// <summary>
    /// The callbacks of <see cref="_pipe"/>.
    /// </summary>
    readonly SteamCallbackPump _callbacks;

    /// <summary>
    /// The sockets of <see cref="_user"/>.
    /// </summary>
    readonly SteamSockets _sockets;

    /// <summary>
    /// The connections and the listen socket.
    /// </summary>
    readonly SteamNetwork _network;

    /// <summary>
    /// Builds the door over a server user made on <paramref name="client"/> and asks Steam to let it in.
    /// </summary>
    SteamServerDoor(SteamInterface client, SteamInterface server, SteamInterface sockets, nint library, (int Pipe, int User) session, int port, int maxPlayers)
    {
        (_library, _client, _server, _port, _maxPlayers) = (library, client, server, port, maxPlayers);
        (_pipe, _user) = session;
        _callbacks = new SteamCallbackPump(_pipe, NativeLibrary.GetExport(library, "Steam_BGetCallback"),
            NativeLibrary.GetExport(library, "Steam_FreeLastCallback"));
        _sockets = new SteamSockets(sockets);
        _network = new SteamNetwork(_sockets, _callbacks);
        _callbacks.Subscribe(SignedInId, _ => SignedIn());
        _callbacks.Subscribe(SignInFailedId, SignInFailed);
        _callbacks.Subscribe(SignedOutId, _ => SignedOut());

        SignIn();
        _thread = new Thread(Pump) { IsBackground = true, Name = "Meitou.SteamDoor", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>
    /// Makes the door on virtual port <paramref name="port"/>; null, with <paramref name="problem"/>, when the Steam client's library is not there or
    /// cannot run a game server. It opens once Steam lets the server in.
    /// </summary>
    public static SteamServerDoor? TryOpen(int port, int maxPlayers, out string? problem)
    {
        if (!SteamAppId.TryClaimKenshi(Environment.CurrentDirectory, out problem)) return null;
        if (SteamClientFile.Find(out problem) is not { } path) return null;

        try
        {
            return Connect(NativeLibrary.Load(path), port, maxPlayers, out problem);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or FileLoadException)
        {
            problem = $"could not load the Steam client library ({e.Message})";
            return null;
        }
    }

    /// <summary>
    /// Makes a game server user in <paramref name="library"/> and the door over it.
    /// </summary>
    static SteamServerDoor? Connect(nint library, int port, int maxPlayers, out string? problem)
    {
        problem = null;
        var client = SteamRuntime.CreateClient(library);
        if (client.IsNull)
        {
            problem = "the Steam client library has no ISteamClient of a version Meitou knows";
            return null;
        }

        int pipe = 0;
        int user = ((delegate* unmanaged[Cdecl]<nint, int*, int, int>)client.Method(3))(client.Pointer, &pipe, GameServerAccount);
        if (pipe == 0 || user == 0)
        {
            problem = "the Steam client library made no game server user";
            return null;
        }

        var server = ServerOf(client, user, pipe);
        var sockets = SteamRuntime.Generic(client, user, pipe, SteamSockets.Version);
        if (!server.IsNull && !sockets.IsNull) return new SteamServerDoor(client, server, sockets, library, (pipe, user), port, maxPlayers);

        problem = $"the Steam client library is too old: it has no {ServerVersions[^1]} or no {SteamSockets.Version}";
        SteamRuntime.Release(library, client, user, pipe);
        return null;
    }

    /// <summary>
    /// The client's <c>ISteamGameServer</c> of the newest version it has (<c>GetISteamGameServer</c>).
    /// </summary>
    static SteamInterface ServerOf(SteamInterface client, int user, int pipe)
    {
        var get = (delegate* unmanaged[Cdecl]<nint, int, int, byte*, nint>)client.Method(6);
        foreach (string version in ServerVersions)
        {
            fixed (byte* name = SteamInterface.Utf8(version))
            {
                nint pointer = get(client.Pointer, user, pipe, name);
                if (pointer != 0) return new SteamInterface(pointer);
            }
        }

        return default;
    }

    #endregion

    #region Sign-in

    /// <summary>
    /// The id of <c>SteamServersConnected_t</c>.
    /// </summary>
    const int SignedInId = 101;

    /// <summary>
    /// The id of <c>SteamServerConnectFailure_t</c>, whose first 4 bytes are the result.
    /// </summary>
    const int SignInFailedId = 102;

    /// <summary>
    /// The id of <c>SteamServersDisconnected_t</c>.
    /// </summary>
    const int SignedOutId = 103;

    /// <summary>
    /// The id the door last opened with.
    /// </summary>
    ulong _steamId;

    /// <summary>
    /// The result of the sign-in that failed last, logged once.
    /// </summary>
    int _failure;

    /// <summary>
    /// The listen socket of <see cref="_steamId"/>; null until Steam lets the server in.
    /// </summary>
    volatile SteamP2PListener? _listener;

    /// <summary>
    /// Says what the server is (<c>InitGameServer</c>, <c>SetProduct</c>, <c>SetGameDescription</c>, <c>SetDedicatedServer</c>) and signs in without an
    /// account (<c>LogOnAnonymous</c>).
    /// </summary>
    void SignIn()
    {
        uint app = uint.Parse(SteamAppId.Kenshi, CultureInfo.InvariantCulture);
        fixed (byte* version = "1.0.0.0"u8)
        fixed (byte* name = "KenshiMO"u8)
        {
            var init = (delegate* unmanaged[Cdecl]<nint, uint, ushort, ushort, uint, uint, byte*, byte>)_server.Method(0);
            init(_server.Pointer, 0, 0, NoQueryPort, 0, app, version);
            ((delegate* unmanaged[Cdecl]<nint, byte*, void>)_server.Method(1))(_server.Pointer, name);
            ((delegate* unmanaged[Cdecl]<nint, byte*, void>)_server.Method(2))(_server.Pointer, name);
        }

        ((delegate* unmanaged[Cdecl]<nint, byte, void>)_server.Method(4))(_server.Pointer, 1);
        ((delegate* unmanaged[Cdecl]<nint, void>)_server.Method(6))(_server.Pointer);
    }

    /// <summary>
    /// Steam let the server in: listens under the id it gave, on a new socket when the id is another one.
    /// </summary>
    void SignedIn()
    {
        _failure = 0;
        ulong id = _sockets.LocalSteamId();
        if (_listener is null || id != _steamId)
        {
            _listener?.Dispose();
            _listener = _network.ListenP2P(_port);
            _listener?.UnlimitedPlayers = _maxPlayers <= 0;
            _steamId = id;
        }

        if (_listener is null || id == 0)
        {
            Console.Error.WriteLine("steam     signed in, but Steam would not listen: nobody can come in");
            return;
        }

        ServerDoor.Open = new($"{id.ToString(CultureInfo.InvariantCulture)}:{_port}", HubProtocol.Version, _maxPlayers);
        Console.WriteLine($"steam     door open on virtual port {_port}, through Valve's relays only");
    }

    /// <summary>
    /// Steam did not let the server in: logged once a reason, as the library keeps trying.
    /// </summary>
    void SignInFailed(ReadOnlySpan<byte> payload)
    {
        int result = payload.Length < 4 ? -1 : BitConverter.ToInt32(payload);
        if (result == _failure) return;

        _failure = result;
        Console.Error.WriteLine($"steam     door closed: Steam does not let the server in (result {result}); it keeps trying");
    }

    /// <summary>
    /// The server lost Steam: nobody new finds it until it is back. The connections there are have a session of their own and stay.
    /// </summary>
    void SignedOut()
    {
        if (_stopping || ServerDoor.Open is null) return;

        ServerDoor.Open = null;
        Console.Error.WriteLine("steam     door closed: the server lost Steam; it keeps trying");
    }

    #endregion

    #region Pump

    /// <summary>
    /// The milliseconds the thread waits when nothing came, without and with connections.
    /// </summary>
    const int IdlePause = 20, BusyPause = 1;

    /// <summary>
    /// How many times <see cref="DrainClosing"/> looks, and the milliseconds between the looks.
    /// </summary>
    const int ClosingRounds = 30, ClosingPause = 10;

    /// <summary>
    /// Takes the callbacks and the received messages.
    /// </summary>
    readonly Thread _thread;

    /// <summary>
    /// Ends <see cref="_thread"/>.
    /// </summary>
    volatile bool _stopping;

    /// <inheritdoc />
    public string Endpoint => $"steam:{_port}";

    /// <inheritdoc />
    public bool TryAccept(out IConnection connection)
    {
        connection = null!;
        return _listener?.TryAccept(out connection) == true;
    }

    /// <summary>
    /// Takes the callbacks and the messages until the door is disposed.
    /// </summary>
    void Pump()
    {
        while (!_stopping)
        {
            int taken = _callbacks.Pump() + _network.Poll();
            if (taken == 0) Thread.Sleep(_network.IsIdle ? IdlePause : BusyPause);
        }
    }

    /// <summary>
    /// Closes the door and the connections, signs the server out and releases its user and pipe.
    /// </summary>
    public void Dispose()
    {
        if (_stopping) return;

        _stopping = true;
        ServerDoor.Open = null;
        _thread.Join(TimeSpan.FromSeconds(2));

        _network.Dispose();
        ((delegate* unmanaged[Cdecl]<nint, void>)_server.Method(7))(_server.Pointer);
        DrainClosing();
        SteamRuntime.Release(_library, _client, _user, _pipe);
    }

    /// <summary>
    /// Takes the callbacks the closing connections and the sign-out post, so the library has let go of them before the pipe is released.
    /// </summary>
    void DrainClosing()
    {
        for (int round = 0; round < ClosingRounds; round++)
        {
            _callbacks.Pump();
            Thread.Sleep(ClosingPause);
        }
    }

    #endregion
}
