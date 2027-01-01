using Meitou.Content;
using Meitou.Game.Host;
using Velopack;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// The game put on a player's computer by its installer: Windows' Setup or Linux's AppImage, both of Velopack. Its own folder is replaced by every
/// update, and an AppImage cannot write in it, so what the game writes goes to the data folder. A build run from any other folder is not installed.
/// </summary>
static class HomeInstall
{
    /// <summary>
    /// Whether this game was installed: Velopack leaves this file beside the executable.
    /// </summary>
    internal static bool Installed { get; } = File.Exists(Path.Combine(AppContext.BaseDirectory, "sq.version"));

    /// <summary>
    /// The AppImage this game runs from; null for any other. The variable alone does not tell: another AppImage's children inherit it.
    /// </summary>
    internal static string? AppImage { get; } =
        Installed && OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("APPIMAGE") is { Length: > 0 } file ? file : null;

    /// <summary>
    /// What starts this game again: an AppImage's own file, as its contents are gone once it closes, else the executable.
    /// </summary>
    internal static string? Program => AppImage ?? Environment.ProcessPath;

    /// <summary>
    /// The folder of the logs: beside the executable, or the data folder's for an installed game.
    /// </summary>
    internal static string LogFolder => Installed ? DataFolder.Root : AppContext.BaseDirectory;

    /// <summary>
    /// The installer's calls, first thing in an installed game: on its first run, before and after an update and before it is removed, it starts the
    /// game only to say so, and this ends the process. An update already downloaded is put in place here too. Saves and settings are never touched.
    /// </summary>
    internal static void RunHooks(string[] args)
    {
        if (Installed && !ServerConfigFile.IsServer(args)) VelopackApp.Build().Run();
    }
}
