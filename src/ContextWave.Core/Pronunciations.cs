using System.Text;
using System.Text.RegularExpressions;

namespace ContextWave.Core;

/// <summary>
/// Words the voice says wrong, each with a spelling it says right, put in place of the word
/// just before it is spoken. The text on screen is not changed.
/// </summary>
public sealed class Pronunciations
{
    public static readonly Pronunciations Empty = new([]);

    private readonly Regex? _pattern;
    private readonly string[] _replacements;
    private readonly int[] _groups = [];

    private Pronunciations(IReadOnlyList<(string Written, string Spoken)> entries)
    {
        Count = entries.Count;
        // Longest first, so "Visual Studio Code" wins over "Visual Studio" and "C#" over "C".
        var sorted = entries.OrderByDescending(e => e.Written.Length).ToArray();
        _replacements = sorted.Select(e => e.Spoken).ToArray();
        if (sorted.Length == 0) return;

        var alternatives = sorted.Select((e, i) =>
        {
            // A lowercase entry matches any case; one with capitals ("US", "IT") only that case.
            var exact = e.Written.Any(char.IsUpper);
            return $"(?<e{i}>{(exact ? "" : "(?i)")}{Regex.Escape(e.Written)})";
        });
        // Whole words only: no letter, digit or underscore just before or after.
        _pattern = new Regex(
            $@"(?<!\w)(?:{string.Join("|", alternatives)})(?!\w)",
            RegexOptions.CultureInvariant,
            TimeSpan.FromSeconds(1));
        _groups = sorted.Select((_, i) => _pattern.GroupNumberFromName($"e{i}")).ToArray();
    }

    /// <summary>How many words the list holds.</summary>
    public int Count { get; }

    /// <summary>
    /// Reads lines of the form <c>written = spoken</c>. Lines starting with # and lines without
    /// text on both sides of the first = are ignored.
    /// </summary>
    public static Pronunciations Parse(string text)
    {
        var entries = new List<(string, string)>();
        foreach (var raw in text.Split('\n'))
        {
            var line = raw.Trim();
            if (line.Length == 0 || line.StartsWith('#')) continue;
            var equals = line.IndexOf('=');
            if (equals < 0) continue;
            var written = line[..equals].Trim();
            var spoken = line[(equals + 1)..].Trim();
            if (written.Length > 0 && spoken.Length > 0) entries.Add((written, spoken));
        }
        return entries.Count == 0 ? Empty : new Pronunciations(entries);
    }

    /// <summary>The text with every listed word in its spoken spelling. Replacements are not looked at again.</summary>
    public string Apply(string text)
    {
        if (_pattern is null) return text;
        try
        {
            return _pattern.Replace(text, match =>
            {
                for (var i = 0; i < _replacements.Length; i++)
                    if (match.Groups[_groups[i]].Success) return _replacements[i];
                return match.Value;
            });
        }
        catch (RegexMatchTimeoutException)
        {
            FileLog.Write("The pronunciation list took too long on a sentence; it was read as written.");
            return text;
        }
    }
}

/// <summary>
/// The pronunciation list kept in a text file the user edits. Read again whenever the file
/// changes, so an edit applies from the next sentence that is made.
/// </summary>
public sealed class PronunciationFile(string path)
{
    /// <summary>What a new list holds: short instructions, then common technical words.</summary>
    public const string Template = """
        # Context Wave pronunciation list. One word per line: written = how to say it.
        # Lowercase matches any case; capitals match only that case. # starts a note.
        # Save with Ctrl+S; changes apply from the next sentence read.

        # Abbreviations
        API = A P I
        CLI = C L I
        GUI = gooey
        JSON = jay-son
        npm = N P M
        OAuth = oh-auth
        YAML = yam-ul

        # Programming words
        async = ay-sink
        enum = ee-num
        kubectl = cube control
        README = read me
        regex = rej-ex
        sudo = soo-doo
        tuple = too-pul

        # Symbols
        .NET = dot net
        C# = C sharp
        C++ = C plus plus

        # Your own words

        """;

    private readonly object _lock = new();
    private Pronunciations _current = Pronunciations.Empty;
    private DateTime? _readAt;

    public string Path { get; } = path;

    public string Apply(string text) => Current().Apply(text);

    /// <summary>Makes the file, with instructions, if it does not exist yet.</summary>
    public void EnsureExists()
    {
        try
        {
            if (File.Exists(Path)) return;
            Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
            using var stream = new FileStream(Path, FileMode.CreateNew, FileAccess.Write);
            stream.Write(Encoding.UTF8.GetBytes(Template.ReplaceLineEndings()));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            // Another process made it first, or the folder cannot be written; nothing to change.
        }
    }

    /// <summary>The list as written, made with the default words first if there is none.</summary>
    public string ReadText()
    {
        EnsureExists();
        return File.ReadAllText(Path);
    }

    /// <summary>Replaces the list; the next sentence made uses it.</summary>
    public void Save(string text)
    {
        Directory.CreateDirectory(System.IO.Path.GetDirectoryName(Path)!);
        AtomicFile.WriteAllText(Path, text);
        lock (_lock) _readAt = null;
    }

    private Pronunciations Current()
    {
        lock (_lock)
        {
            try
            {
                EnsureExists();
                var written = File.GetLastWriteTimeUtc(Path);
                if (written == _readAt) return _current;
                _current = Pronunciations.Parse(File.ReadAllText(Path));
                _readAt = written;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Being saved by an editor right now, or unreadable: keep the list from last time.
                FileLog.Write($"Could not read the pronunciation list: {ex.Message}");
            }
            return _current;
        }
    }
}
