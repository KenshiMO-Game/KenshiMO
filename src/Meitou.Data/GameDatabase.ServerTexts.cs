using Meitou.Content;
using Meitou.Data.Fcs;
using Meitou.Localisation;

namespace Meitou.Data;

public sealed partial class GameDatabase
{
    /// <summary>
    /// The texts of this data by those a server in language <paramref name="server"/> uses for the same records (<see cref="ServerTexts.Records"/>):
    /// names, descriptions, dialogue lines. English comes from what the language's own translation file says it translated. The words are what each
    /// word swap (<c>/HIM/</c>) says first here, for a line whose other language has no such word.
    /// </summary>
    public (IEnumerable<KeyValuePair<string, string>> Texts, IReadOnlyDictionary<string, string> Words) TextsBy(GameInstall install, string server)
    {
        const string original = "_original_";
        bool english = server == GameLanguage.DefaultCode;
        string? path = GameLanguage.TranslationOf(install, english ? Loc.Language.Code : server);
        List<KeyValuePair<string, string>> texts = [];
        Dictionary<string, string> names = [];
        HashSet<string> own = [.. _records.Values.Select(r => r.Name)];
        if (path is not null && path.EndsWith(".translation", StringComparison.OrdinalIgnoreCase))
        {
            var loader = new FcsGameLoader(File.ReadAllBytes(path), AsGameBytes(path), AsGameBytes(""), new FcsLoaderSession(), _records.ContainsKey);
            while (loader.Next() is { } source)
            {
                if (_records.GetValueOrDefault(source.StringId) is not { } record) continue;
                string name = english ? record.BaseName : source.Name;
                // one name there can be several records here, a town and its changed states ("Squin (override) destroyed"): a name used here too is
                // the same, else the shortest is the plain one
                string to = own.Contains(name) ? name : record.Name;
                if (!names.TryGetValue(name, out string? plain) || to.Length < plain.Length) names[name] = to;
                foreach (var (field, text) in source.Strings)
                {
                    if (field.StartsWith(original, StringComparison.Ordinal) != english) continue;
                    if (record.Strings.GetValueOrDefault(english ? field[original.Length..] : field) is { Length: > 0 } here && here != text) texts.Add(new(text, here));
                }
            }
        }

        Dictionary<string, string> words = [];
        foreach (var swap in _records.Values.Where(r => r.Type == FcsRecordType.WordSwaps))
        {
            foreach (var line in swap.GetReferences("lines"))
            {
                if (_records.GetValueOrDefault(line.TargetStringId)?.Strings.GetValueOrDefault("text0") is not { } word) continue;
                words.TryAdd(swap.Name.Trim('/'), word);
                break;
            }
        }

        return (names.Concat(texts), words);
    }
}
