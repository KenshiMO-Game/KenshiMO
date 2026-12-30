using System.Runtime.InteropServices;
using Meitou.Steam;

namespace Meitou.Game.Host.Steamworks;

/// <summary>
/// Meitou's own connection to the running Steam client, for what Kenshi's 2016 <c>steam_api64.dll</c> cannot do (docs/replication.md "## Steam"): the
/// client's library (<see cref="SteamClientFile"/>) is loaded, its <c>CreateInterface</c> gives <c>ISteamClient</c>, a pipe and the global user are made as
/// <c>SteamAPI_Init</c> does, and the interfaces of the versions below are asked for through <c>GetISteamGenericInterface</c>. A client without them
/// makes <see cref="TryStart"/> say why and return null. A thread takes the callbacks and the received messages until the runtime is disposed.
/// </summary>
sealed unsafe class SteamRuntime : IDisposable
{
    #region Start

    /// <summary>
    /// The <c>ISteamClient</c> versions tried, newest first (the slots used are the same in all of them).
    /// </summary>
    static readonly string[] ClientVersions = ["SteamClient023", "SteamClient022", "SteamClient021"];

    /// <summary>
    /// The version <see cref="Release"/> asks for <c>BShutdownIfAllPipesClosed</c> and its slot there, one lower from 022 on.
    /// </summary>
    const string ShutdownVersion = "SteamClient021";

    /// <inheritdoc cref="ShutdownVersion"/>
    const int ShutdownSlot = 23;

    /// <summary>
    /// The matchmaking interface's version.
    /// </summary>
    const string MatchmakingVersion = "SteamMatchMaking009";

    /// <summary>
    /// The friends interface's version.
    /// </summary>
    const string FriendsVersion = "SteamFriends018";

    /// <summary>
    /// The utils interface's version.
    /// </summary>
    const string UtilsVersion = "SteamUtils011";

    /// <summary>
    /// The user interface's version.
    /// </summary>
    const string UserVersion = "SteamUser023";

    /// <summary>
    /// The apps interface's version.
    /// </summary>
    const string AppsVersion = "STEAMAPPS_INTERFACE_VERSION008";

    /// <summary>
    /// How many times <see cref="DrainClosing"/> looks.
    /// </summary>
    const int ClosingRounds = 20;

    /// <summary>
    /// The milliseconds the thread waits when nothing came and there are no connections.
    /// </summary>
    const int IdlePause = 50;

    /// <summary>
    /// The milliseconds the thread waits when nothing came and there are connections.
    /// </summary>
    const int BusyPause = 1;

    /// <summary>
    /// The milliseconds <see cref="DrainClosing"/> waits between the looks.
    /// </summary>
    const int ClosingPause = 10;

    /// <summary>
    /// The client's <c>ISteamClient</c> and the user and pipe made on it.
    /// </summary>
    readonly SteamInterface _client;

    /// <summary>
    /// The client's library.
    /// </summary>
    readonly nint _library;

    /// <summary>
    /// The pipe to the client (<c>CreateSteamPipe</c>).
    /// </summary>
    readonly int _pipe;

    /// <summary>
    /// The global user connected on the pipe (<c>ConnectToGlobalUser</c>).
    /// </summary>
    readonly int _user;

    /// <summary>
    /// Ends the thread.
    /// </summary>
    volatile bool _stopping;

    /// <summary>
    /// The thread that takes the callbacks and the messages.
    /// </summary>
    readonly Thread _thread;

    /// <summary>
    /// Builds the runtime over a connected client; <see cref="TryStart"/> makes them.
    /// </summary>
    SteamRuntime(SteamInterface client, int user, int pipe, nint library, SteamInterface sockets)
    {
        (_client, _library) = (client, library);
        (_pipe, _user) = (pipe, user);
        nint next = NativeLibrary.GetExport(library, "Steam_BGetCallback");
        nint free = NativeLibrary.GetExport(library, "Steam_FreeLastCallback");
        Callbacks = new SteamCallbackPump(pipe, next, free);
        Sockets = new SteamSockets(sockets);
        LocalSteamId = Sockets.LocalSteamId();
        Utils = new SteamCalls(Generic(client, user, pipe, UtilsVersion), Callbacks);
        Network = new SteamNetwork(Sockets, Callbacks);
        Presence = new SteamPresence(Generic(client, user, pipe, FriendsVersion), Callbacks);
        Lobbies = new SteamLobbies(Generic(client, user, pipe, MatchmakingVersion), Utils);
        Account = new SteamAccount(Generic(client, user, pipe, UserVersion), Generic(client, user, pipe, AppsVersion));
        _thread = new Thread(Pump) { IsBackground = true, Name = "Meitou.Steam", Priority = ThreadPriority.AboveNormal };
        _thread.Start();
    }

    /// <summary>
    /// Connects to the running Steam client. Null, with <paramref name="skipped"/> saying why, when this process is not set up as Kenshi on Steam, the
    /// client or its library is not there, it refuses a pipe or a user (not running, not signed in), or it lacks the networking interface (an old client).
    /// </summary>
    public static SteamRuntime? TryStart(out string? skipped)
    {
        skipped = null;
        if (!SteamAppId.TryUseKenshi(Environment.CurrentDirectory, out skipped)) return null;
        if (SteamClientFile.Find(out skipped) is not { } path) return null;

        try
        {
            return Connect(path, out skipped);
        }
        catch (Exception e) when (e is DllNotFoundException or EntryPointNotFoundException or BadImageFormatException or FileLoadException)
        {
            skipped = $"could not load the Steam client library ({e.Message})";
            return null;
        }
    }

    /// <summary>
    /// Loads the library at <paramref name="path"/> and makes the runtime over it. The library stays loaded for the life of the process: the client's
    /// own threads run in it.
    /// </summary>
    static SteamRuntime? Connect(string path, out string? skipped)
    {
        skipped = null;
        nint library = NativeLibrary.Load(path);
        var client = CreateClient(library);
        if (client.IsNull)
        {
            skipped = "the Steam client library has no ISteamClient of a version Meitou knows";
            return null;
        }

        int pipe = ((delegate* unmanaged[Cdecl]<nint, int>)client.Method(0))(client.Pointer);
        int user = pipe == 0 ? 0 : ((delegate* unmanaged[Cdecl]<nint, int, int>)client.Method(2))(client.Pointer, pipe);
        if (pipe == 0 || user == 0)
        {
            skipped = pipe == 0 ? "the Steam client gave no pipe (is it running?)" : "the Steam client has no signed-in user";
            return null;
        }

        var sockets = Generic(client, user, pipe, SteamSockets.Version);
        if (!sockets.IsNull) return new SteamRuntime(client, user, pipe, library, sockets);

        skipped = $"the Steam client is too old: it has no {SteamSockets.Version}";
        ((delegate* unmanaged[Cdecl]<nint, int, byte>)client.Method(1))(client.Pointer, pipe);
        return null;
    }

    /// <summary>
    /// The client's <c>ISteamClient</c> of the newest version it has.
    /// </summary>
    internal static SteamInterface CreateClient(nint library)
    {
        foreach (string version in ClientVersions)
        {
            var client = ClientOf(library, version);
            if (!client.IsNull) return client;
        }

        return default;
    }

    /// <summary>
    /// The client's <c>ISteamClient</c> of <paramref name="version"/> (the library's <c>CreateInterface</c>); null for one it lacks.
    /// </summary>
    static SteamInterface ClientOf(nint library, string version)
    {
        var create = (delegate* unmanaged[Cdecl]<byte*, int*, nint>)NativeLibrary.GetExport(library, "CreateInterface");
        int code = 0;
        fixed (byte* name = SteamInterface.Utf8(version))
            return new SteamInterface(create(name, &code));
    }

    /// <summary>
    /// Releases <paramref name="user"/> and its pipe (<c>ReleaseUser</c>, <c>BReleaseSteamPipe</c>) and, when no other pipe is open, ends the library's
    /// threads (<c>BShutdownIfAllPipesClosed</c>): one still running while the process ends crashes it.
    /// </summary>
    internal static void Release(nint library, SteamInterface client, int user, int pipe)
    {
        ((delegate* unmanaged[Cdecl]<nint, int, int, void>)client.Method(4))(client.Pointer, pipe, user);
        ((delegate* unmanaged[Cdecl]<nint, int, byte>)client.Method(1))(client.Pointer, pipe);

        var last = ClientOf(library, ShutdownVersion);
        if (!last.IsNull) ((delegate* unmanaged[Cdecl]<nint, byte>)last.Method(ShutdownSlot))(last.Pointer);
    }

    /// <summary>
    /// The interface of <paramref name="version"/> (<c>GetISteamGenericInterface</c>, slot 12 of <c>ISteamClient</c>); null for one the client lacks.
    /// </summary>
    internal static SteamInterface Generic(SteamInterface client, int user, int pipe, string version)
    {
        fixed (byte* name = SteamInterface.Utf8(version))
            return new SteamInterface(((delegate* unmanaged[Cdecl]<nint, int, int, byte*, nint>)client.Method(12))(client.Pointer, user, pipe, name));
    }

    #endregion

    #region Parts

    /// <summary>
    /// The callbacks of this runtime's pipe.
    /// </summary>
    public SteamCallbackPump Callbacks { get; }

    /// <summary>
    /// <c>ISteamNetworkingSockets</c>.
    /// </summary>
    public SteamSockets Sockets { get; }

    /// <summary>
    /// <c>ISteamUtils</c> and the results of asynchronous calls.
    /// </summary>
    public SteamCalls Utils { get; }

    /// <summary>
    /// The connections and listeners over <see cref="Sockets"/>.
    /// </summary>
    public SteamNetwork Network { get; }

    /// <summary>
    /// Rich Presence and the join requests of Steam's Join Game.
    /// </summary>
    public SteamPresence Presence { get; }

    /// <summary>
    /// Lobbies (<c>ISteamMatchMaking</c>).
    /// </summary>
    public SteamLobbies Lobbies { get; }

    /// <summary>
    /// What Steam says of the signed-in user.
    /// </summary>
    public SteamAccount Account { get; }

    /// <summary>
    /// The signed-in user's Steam id.
    /// </summary>
    public ulong LocalSteamId { get; }

    #endregion

    #region Pump

    /// <summary>
    /// Takes the callbacks and received messages about every millisecond until the runtime is disposed.
    /// </summary>
    void Pump()
    {
        while (!_stopping)
        {
            int taken = Callbacks.Pump() + Network.Poll();
            if (taken == 0) Thread.Sleep(Network.IsIdle ? IdlePause : BusyPause);
        }
    }

    /// <summary>
    /// Stops the thread, closes the connections and listeners, leaves the lobby, clears Rich Presence and releases the pipe.
    /// </summary>
    public void Dispose()
    {
        if (_stopping) return;

        _stopping = true;
        if (Thread.CurrentThread != _thread) _thread.Join(TimeSpan.FromSeconds(2));

        Lobbies.Dispose();
        Presence.Dispose();
        Network.Dispose();
        DrainClosing();
        Release(_library, _client, _user, _pipe);
    }

    /// <summary>
    /// Takes the callbacks the closing connections post for a moment, so the library has let go of their sockets before the pipe is released (it logs
    /// an assertion, and sends a crash report, when sockets are still open as it shuts down).
    /// </summary>
    void DrainClosing()
    {
        for (int round = 0; round < ClosingRounds; round++)
        {
            Callbacks.Pump();
            Thread.Sleep(ClosingPause);
        }
    }

    #endregion
}
