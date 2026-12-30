using System.Text.RegularExpressions;
using Meitou.Content;

namespace Meitou.Game.Kenshimo;

/// <summary>
/// The Steam user of this machine as Steam itself keeps them on disk, for the title only: it is read, shown and sent nowhere, and proves nothing
/// about who plays.
/// </summary>
/// <param name="Name">The name they show on Steam.</param>
/// <param name="AvatarFile">Their avatar's PNG; null when Steam has not kept it.</param>
sealed partial record SteamProfile(string Name, string? AvatarFile)
{
    /// <summary>
    /// The user who signed in last, of the first Steam folder that has one; null without Steam.
    /// </summary>
    internal static SteamProfile? Find() => GameInstall.SteamFolders().Select(In).FirstOrDefault(p => p is not null);

    /// <summary>
    /// The user who signed in last to the Steam at <paramref name="folder"/> (<c>config/loginusers.vdf</c>); null for none.
    /// </summary>
    static SteamProfile? In(string folder)
    {
        string config = Path.Combine(folder, "config"), users;
        try
        {
            users = File.ReadAllText(Path.Combine(config, "loginusers.vdf"));
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { return null; }

        var last = User().Matches(users).MaxBy(u => (Value(u, "MostRecent") == "1", long.TryParse(Value(u, "Timestamp"), out long at) ? at : 0));
        if (last is null || Value(last, "PersonaName") is not { Length: > 0 } name) return null;

        string avatar = Path.Combine(config, "avatarcache", last.Groups[1].Value + ".png");
        return new(name, File.Exists(avatar) ? avatar : null);
    }

    /// <summary>
    /// The value of <paramref name="key"/> (Steam writes its case either way) in <paramref name="user"/>'s block; "" for none.
    /// </summary>
    static string Value(Match user, string key)
    {
        var pair = Pair().Matches(user.Groups[2].Value).FirstOrDefault(p => p.Groups[1].Value.Equals(key, StringComparison.OrdinalIgnoreCase));
        return pair is null ? "" : Escaped().Replace(pair.Groups[2].Value, "$1");
    }

    /// <summary>
    /// A user's id and block.
    /// </summary>
    [GeneratedRegex("""
        "(\d{17})"\s*\{((?:[^"}]|"(?:[^"\\]|\\.)*")*)\}
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex User();

    /// <summary>
    /// A key and its value.
    /// </summary>
    [GeneratedRegex("""
        "(\w+)"\s+"((?:[^"\\]|\\.)*)"
        """, RegexOptions.IgnorePatternWhitespace)]
    private static partial Regex Pair();

    /// <summary>
    /// A character written after a backslash.
    /// </summary>
    [GeneratedRegex(@"\\(.)")]
    private static partial Regex Escaped();
}
