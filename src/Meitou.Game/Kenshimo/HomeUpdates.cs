using System.Diagnostics;
using Velopack;
using Velopack.Sources;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// How far a new version is.
/// </summary>
enum UpdateStage
{
    /// <summary>
    /// None is known: this is the newest, or the site did not answer.
    /// </summary>
    None,

    /// <summary>
    /// It is on its way.
    /// </summary>
    Downloading,

    /// <summary>
    /// It is here and waits for the game to start again.
    /// </summary>
    Ready,
}

/// <summary>
/// The new versions of an installed game (<see cref="HomeInstall"/>), from the folder of the site <c>kenshimo.json</c> names. The server takes its own
/// version only, so the site's is the one to have, older or newer: the title fetches it on its own and its main button then starts the game again in it.
/// </summary>
sealed class HomeUpdates
{
    /// <summary>
    /// How often the title asks the site.
    /// </summary>
    static readonly TimeSpan CheckEvery = TimeSpan.FromMinutes(10);

    /// <summary>
    /// Velopack's side; null where there is nothing to update.
    /// </summary>
    readonly UpdateManager? _manager;

    /// <summary>
    /// The check or download under way, on a worker.
    /// </summary>
    Task? _work;

    /// <summary>
    /// When the site was last asked (<see cref="Stopwatch.GetTimestamp"/>); null to ask at once.
    /// </summary>
    long? _askedAt;

    /// <summary>
    /// The version found.
    /// </summary>
    volatile UpdateInfo? _found;

    /// <summary>
    /// Whether <see cref="_found"/> is downloaded, and how much of it is, in percent.
    /// </summary>
    volatile bool _ready;

    /// <inheritdoc cref="_ready"/>
    volatile int _percent;

    /// <summary>
    /// The versions in the folder <paramref name="page"/>; none for a game that is not installed or a file that names no folder.
    /// </summary>
    internal HomeUpdates(string? page)
    {
        if (!HomeInstall.Installed || string.IsNullOrWhiteSpace(page)) return;

        _manager = new(new SimpleWebSource(page), new UpdateOptions { AllowVersionDowngrade = true });
    }

    /// <summary>
    /// How far the new version is.
    /// </summary>
    internal UpdateStage Stage => _found is null ? UpdateStage.None : _ready ? UpdateStage.Ready : UpdateStage.Downloading;

    /// <summary>
    /// The new version's number; "" while there is none.
    /// </summary>
    internal string Version => _found?.TargetFullRelease.Version.ToString() ?? "";

    /// <summary>
    /// How much of it is downloaded, in percent.
    /// </summary>
    internal int Percent => _percent;

    /// <summary>
    /// Once a frame on the title: asks the site when it is time.
    /// </summary>
    internal void Poll()
    {
        if (_manager is null || _ready || _work is { IsCompleted: false }) return;
        if (_askedAt is { } asked && Stopwatch.GetElapsedTime(asked) < CheckEvery) return;

        _askedAt = Stopwatch.GetTimestamp();
        _work = Task.Run(FetchAsync);
    }

    /// <summary>
    /// Asks the site again at the next <see cref="Poll"/>: the server turned out to run another version.
    /// </summary>
    internal void AskAgain() => _askedAt = null;

    /// <summary>
    /// Has the updater wait for this game to close, put the new version in its place and start it; the caller closes the game.
    /// </summary>
    internal void ApplyOnExit()
    {
        if (_ready && _found is { } found) _manager!.WaitExitThenApplyUpdates(found.TargetFullRelease, silent: false, restart: true);
    }

    /// <summary>
    /// Looks for a version and downloads it. A site that does not answer leaves the game as it is, and is asked again later.
    /// </summary>
    async Task FetchAsync()
    {
        try
        {
            if (await _manager!.CheckForUpdatesAsync().ConfigureAwait(false) is not { } found) return;

            Console.WriteLine($"kenshimo  version {found.TargetFullRelease.Version} found, downloading");
            _percent = 0;
            _found = found;
            await _manager.DownloadUpdatesAsync(found, percent => _percent = percent).ConfigureAwait(false);
            _ready = true;
            Console.WriteLine("kenshimo  new version downloaded");
        }
        catch (Exception e)   // the network's, the disk's and Velopack's own: none may stop the game
        {
            _found = null;
            Console.WriteLine($"kenshimo  no update: {e.Message}");
        }
    }
}
