namespace Meitou.Game.Host.Steamworks;

/// <summary>
/// What the Steam client says of its user: <c>ISteamUser</c> and <c>ISteamApps</c>. An interface the client lacks answers yes: the server has the last
/// word, and a player is not kept out for an old client.
/// </summary>
sealed unsafe class SteamAccount(SteamInterface user, SteamInterface apps)
{
    /// <summary>
    /// Whether the client is connected to Steam with its user signed in (<c>BLoggedOn</c>).
    /// </summary>
    public bool SignedIn => user.IsNull || ((delegate* unmanaged[Cdecl]<nint, byte>)user.Method(1))(user.Pointer) != 0;

    /// <summary>
    /// Whether the user may play the app <paramref name="appId"/> (<c>BIsSubscribedApp</c>).
    /// </summary>
    public bool Owns(uint appId) => apps.IsNull || ((delegate* unmanaged[Cdecl]<nint, uint, byte>)apps.Method(6))(apps.Pointer, appId) != 0;
}
