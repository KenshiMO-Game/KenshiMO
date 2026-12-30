using System.Diagnostics;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// How fast a loading picture draws itself: at a pace of its own, the same on a quick load as on a slow one, never ahead of what the load allows. The
/// time a held frame took is not made up for, so the picture goes on where it was instead of jumping.
/// </summary>
/// <param name="seconds">How long the whole picture takes; 0 follows the load at once.</param>
/// <param name="longestStep">The most seconds one frame moves it by.</param>
sealed class LoadingPace(double seconds, double longestStep)
{
    /// <summary>
    /// A frame no longer than this is an even one, how many seconds of them in a row make the frames steady, and how long that is waited for: a
    /// machine that never gets there draws all the same.
    /// </summary>
    const double EvenFrame = 0.04, SteadyRun = 0.2, LongestWait = 4;

    /// <summary>
    /// How much faster a hurried picture draws, how quickly the pace is taken up, and how it slows down before its limit.
    /// </summary>
    const double Hurry = 6, Eagerness = 5, Braking = 8;

    /// <summary>
    /// When the last frame was drawn (a <see cref="Stopwatch"/> timestamp); 0 before the first.
    /// </summary>
    long _last;

    /// <summary>
    /// Seconds of even frames in a row, seconds waited for them, and the pace now.
    /// </summary>
    double _even, _waited, _speed;

    /// <summary>
    /// How much of the picture is drawn, 0..1.
    /// </summary>
    internal float Done { get; private set; }

    /// <summary>
    /// The seconds the last frame moves things by.
    /// </summary>
    internal double Step { get; private set; }

    /// <summary>
    /// The player asked for the rest at once.
    /// </summary>
    internal bool Hurried { get; set; }

    /// <summary>
    /// The frames come evenly: what moves now is seen to move smoothly.
    /// </summary>
    internal bool Steady => _even >= SteadyRun || _waited >= LongestWait;

    /// <summary>
    /// Starts again with <paramref name="done"/> of the picture drawn.
    /// </summary>
    internal void Restart(float done = 0)
    {
        (_last, _even, _waited, _speed, Step) = (0, 0, 0, 0, 0);
        (Done, Hurried) = (done, false);
    }

    /// <summary>
    /// Waits for <see cref="Steady"/> frames anew.
    /// </summary>
    internal void Settle() => (_even, _waited) = (0, 0);

    /// <summary>
    /// A frame is drawn: its time is taken, and the picture, unless it is held, comes nearer to <paramref name="limit"/>.
    /// </summary>
    internal void Frame(float limit, bool held = false)
    {
        long now = Stopwatch.GetTimestamp();
        double passed = _last == 0 ? 0 : Stopwatch.GetElapsedTime(_last, now).TotalSeconds;
        _last = now;
        _even = passed <= EvenFrame ? _even + passed : 0;
        _waited += passed;
        Step = Math.Min(passed, longestStep);
        if (held) return;

        double left = limit - Done;
        if (left <= 0.003 || seconds <= 0)
        {
            Done = Math.Max(Done, limit);
            return;
        }

        double haste = Hurried ? Hurry : 1, brake = left * Braking * haste;
        _speed += (Math.Min(haste / seconds, brake) - _speed) * Math.Min(1, Step * Eagerness * haste);
        Done = (float)Math.Min(limit, Done + Math.Min(_speed, brake) * Step);
    }
}
