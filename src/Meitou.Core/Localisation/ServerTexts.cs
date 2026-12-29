using System.Collections.Concurrent;
using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;

namespace Meitou.Localisation;

/// <summary>
/// The texts a server wrote in its own language, shown in the player's. A server sends notices, dialogue and menus as finished text; this finds the
/// message or record text each was written from, in the server's language, and writes it again in the player's, its names and numbers included. A
/// text it does not recognise shows as it came. KenshiMO fork only (docs/formats/localisation.md "Server texts").
/// </summary>
public static partial class ServerTexts
{
    /// <summary>
    /// The language KenshiMO's own server texts are written in, whatever the server's language.
    /// </summary>
    const string OwnLanguage = "es_ES";

    /// <summary>
    /// How many texts are remembered before starting over.
    /// </summary>
    const int Remembered = 4000;

    /// <summary>
    /// The record texts of the player's game by those of the server's language (its code), and the words that stand for a dialogue token the server's
    /// language does not use; set by the game once its data is loaded.
    /// </summary>
    public static Func<string, (IEnumerable<KeyValuePair<string, string>> Texts, IReadOnlyDictionary<string, string> Words)>? Records
    {
        get;
        set
        {
            field = value;
            string server = s_server;   // a server can say its language before the data is read
            s_server = "";
            Use(server);
        }
    }

    static volatile Table? s_table;
    static string s_server = "";

    /// <summary>
    /// The language of the server this game plays on ("" none, or a game of its own): reads what is needed to tell its texts in another task, and
    /// until then they show as they come.
    /// </summary>
    public static void Use(string server)
    {
        if (server == s_server) return;

        s_server = server;
        s_table = null;
        if (server.Length == 0 || (server == Loc.Language.Code && server == OwnLanguage)) return;

        Task.Run(() =>
        {
            try
            {
                var table = Read(server);
                if (s_server == server) s_table = table;
            }
            catch (Exception e)   // nobody awaits this task: say it, and the game goes on with the texts as they come
            {
                Console.Error.WriteLine($"locale    server texts in {server}: {e.Message}; shown as they come");
            }
        });
    }

    /// <summary>
    /// <paramref name="text"/>, from the server, in the player's language.
    /// </summary>
    public static string Of(string text) => s_table is { } table && text.Length > 0 ? table.Of(text) : text;

    /// <summary>
    /// <paramref name="name"/>, from the server, in the player's language when it is a record's own name ("Bandit"); a name someone gave stays.
    /// </summary>
    public static string Name(string name) => s_table?.Name(name) ?? name;

    static Table Read(string server)
    {
        var table = new Table(CultureOf(server), CultureOf(Loc.Language.Code));
        if (server != Loc.Language.Code)
        {
            var theirs = GettextCatalog.Load(GameLanguage.MessagesOf(server));
            var own = MeitouTranslations.Load(server, (IEnumerable<string>?)null);
            foreach (var (english, written) in Loc.Messages().Concat(theirs.Messages).Concat(own.Messages))
            {
                if (english.Contains('\u0004') || english.Length == 0) continue;
                table.Add(theirs.Find(english) ?? own.Find(english) ?? english, Loc.Tr(english));
            }

            if (Records?.Invoke(server) is { } records)
            {
                table.Words = records.Words;
                foreach (var (from, to) in records.Texts) table.Add(from, to);
            }
        }

        bool same = Loc.Language.Code == OwnLanguage;
        foreach (var (spanish, english) in OwnMessages()) table.Add(spanish, same ? spanish : english, CultureOf(OwnLanguage));
        return table;
    }

    /// <summary>
    /// KenshiMO's own server texts: Spanish, and English for every other language.
    /// </summary>
    public static IEnumerable<KeyValuePair<string, string>> OwnMessages()
    {
        using var stream = typeof(ServerTexts).Assembly.GetManifestResourceStream("Meitou.kenshimo.po")!;
        using var reader = new StreamReader(stream, Encoding.UTF8);
        return GettextCatalog.ReadPo(reader.ReadToEnd()).Messages.Where(m => m.Key.Length > 0).ToArray();
    }

    static CultureInfo CultureOf(string code) => code == GameLanguage.DefaultCode ? CultureInfo.InvariantCulture : CultureInfo.GetCultureInfo(code.Replace('_', '-'));

    [GeneratedRegex(@"\{(\d+)[^}]*\}|/([A-Z_0-9]+)/")]
    private static partial Regex Hole();

    /// <summary>
    /// The texts of one language by those of another. Built in one thread, then only read.
    /// </summary>
    internal sealed class Table(CultureInfo from, CultureInfo to)
    {
        /// <summary>
        /// A text with holes: its fixed parts, one more than its holes, and what it says in the other language.
        /// </summary>
        sealed record Pattern(string[] Parts, string[] Holes, string To, string Longest, int Weight, CultureInfo Culture);

        readonly Dictionary<string, string> _whole = new(StringComparer.Ordinal);
        readonly List<Pattern> _patterns = [];
        readonly HashSet<string> _known = new(StringComparer.Ordinal);
        readonly ConcurrentDictionary<string, string> _told = new(StringComparer.Ordinal);

        internal IReadOnlyDictionary<string, string> Words { get; set; } = new Dictionary<string, string>();

        /// <summary>
        /// Adds a text; the first of two alike stays.
        /// </summary>
        internal void Add(string text, string other, CultureInfo? culture = null)
        {
            if (text.Length == 0 || !_known.Add(text)) return;

            var holes = Hole().Matches(text);
            if (holes.Count == 0)
            {
                _whole[text] = other;
                return;
            }

            List<string> parts = [];
            int at = 0;
            foreach (Match hole in holes)
            {
                parts.Add(text[at..hole.Index]);
                at = hole.Index + hole.Length;
            }

            parts.Add(text[at..]);
            int weight = parts.Sum(p => p.Count(char.IsLetter));
            if (weight < 3) return;   // almost nothing but holes: it would match anything

            _patterns.Add(new([.. parts], [.. holes.Select(NameOf)], other, parts.MaxBy(p => p.Length)!, weight, culture ?? from));
        }

        static string NameOf(Match hole) => hole.Groups[1].Success ? hole.Groups[1].Value : hole.Groups[2].Value;

        internal string? Name(string name) => _whole.GetValueOrDefault(name);

        internal string Of(string text)
        {
            if (_told.TryGetValue(text, out string? told)) return told;

            told = Tell(text, 0) ?? (text.Contains('\n') ? string.Join('\n', text.Split('\n').Select(l => Tell(l, 0) ?? l)) : text);
            if (_told.Count >= Remembered) _told.Clear();
            return _told[text] = told;
        }

        string? Tell(string text, int depth)
        {
            if (_whole.TryGetValue(text, out string? whole)) return whole;
            if (depth > 3) return null;

            Pattern? best = null;
            string[]? held = null;
            foreach (var pattern in _patterns)
            {
                if (best is not null && pattern.Weight <= best.Weight) continue;
                if (!text.Contains(pattern.Longest, StringComparison.Ordinal) || Match(pattern, text) is not { } found) continue;
                (best, held) = (pattern, found);
            }

            return best is null ? null : Hole().Replace(best.To, hole => Fill(best, held!, hole, depth));
        }

        /// <summary>
        /// What fills the holes of <paramref name="pattern"/> in <paramref name="text"/>; null when it was not written from it.
        /// </summary>
        static string[]? Match(Pattern pattern, string text)
        {
            var parts = pattern.Parts;
            string last = parts[^1];
            if (!text.StartsWith(parts[0], StringComparison.Ordinal) || !text.EndsWith(last, StringComparison.Ordinal)) return null;

            string[] held = new string[pattern.Holes.Length];
            int at = parts[0].Length, end = text.Length - last.Length;
            if (end < at) return null;
            for (int i = 0; i < held.Length; i++)
            {
                int next = i == held.Length - 1 ? end : text.IndexOf(parts[i + 1], at, StringComparison.Ordinal);
                if (next < at || next > end) return null;
                held[i] = text[at..next];
                at = next + (i == held.Length - 1 ? 0 : parts[i + 1].Length);
            }

            return held;
        }

        string Fill(Pattern pattern, string[] held, Match hole, int depth)
        {
            string name = NameOf(hole);
            int i = Array.IndexOf(pattern.Holes, name);
            if (i < 0) return Words.GetValueOrDefault(name, "");

            string value = held[i];
            if (!hole.Value.Contains("num", StringComparison.Ordinal)) return Value(value, depth);
            return decimal.TryParse(value, NumberStyles.Number, pattern.Culture, out decimal n) ? n.ToString("#,0.######", to) : value;
        }

        /// <summary>
        /// What a hole held: a name, a text of its own, some of one thing (<c>Iron Plates x3</c>) or a list of them.
        /// </summary>
        string Value(string text, int depth)
        {
            if (text.Length == 0) return text;
            string?[] each = text.Contains(", ", StringComparison.Ordinal) ? [.. text.Split(", ").Select(t => Tell(t, depth + 1))] : [];
            if (each.Length > 0 && !each.Contains(null)) return string.Join(", ", each);
            if (Tell(text, depth + 1) is { } told) return told;

            int times = text.LastIndexOf(" x", StringComparison.Ordinal);
            if (times > 0 && int.TryParse(text.AsSpan(times + 2), NumberStyles.None, CultureInfo.InvariantCulture, out _))
                return Value(text[..times], depth + 1) + text[times..];

            return each.Length == 0 ? text : string.Join(", ", text.Split(", ").Zip(each, (t, known) => known ?? t));
        }
    }
}
