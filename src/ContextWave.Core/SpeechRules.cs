using System.Text.RegularExpressions;

namespace ContextWave.Core;

public static partial class SpeechRules
{
    public const int HeadingPauseMs = 600;
    public const int ParagraphPauseMs = 250;
    public const int ListItemPauseMs = 200;
    public const string CodeBlockAnnouncement = "code block";
    public const string DiagramAnnouncement = "diagram";

    /// <summary>Fenced code in this language is drawn as a diagram in the reading pane.</summary>
    public const string DiagramLanguage = "mermaid";

    [GeneratedRegex(
        @"</?(?:a|b|blockquote|br|code|details|div|em|h[1-6]|hr|i|img|kbd|li|ol|p|pre|s|script|span|strong|style|sub|summary|sup|table|tbody|td|th|thead|tr|u|ul)\b[^>]*>|<!--.*?-->",
        RegexOptions.IgnoreCase)]
    private static partial Regex HtmlTag();

    [GeneratedRegex(@"https?://\S+")]
    private static partial Regex BareUrl();

    // Surrogate pairs cover most emoji; the BMP ranges cover arrows, symbols and dingbats.
    [GeneratedRegex(@"[\uD800-\uDBFF][\uDC00-\uDFFF]|[←-⇿⌀-➿⬀-⯿️‍]")]
    private static partial Regex Emoji();

    [GeneratedRegex(@"([.!?]+)([""'”’)\]]+)$")]
    private static partial Regex ClosersAfterEnd();

    [GeneratedRegex(@"\(\s*\)")]
    private static partial Regex EmptyBrackets();

    // An aside starts the sentence or follows a space, and ends before a space or punctuation.
    [GeneratedRegex(@"(^|\s)\(([^()]*)\)(?=[\s.,;:!?]|$)")]
    private static partial Regex BracketAside();

    [GeneratedRegex(@"\s+,")]
    private static partial Regex SpaceBeforeComma();

    [GeneratedRegex(@",+\s*([.,;:!?])")]
    private static partial Regex CommaBeforePunctuation();

    [GeneratedRegex(@"\s+")]
    private static partial Regex Whitespace();

    public static string Clean(string text)
    {
        text = HtmlTag().Replace(text, "");
        text = BareUrl().Replace(text, "");
        text = Emoji().Replace(text, "");
        text = DropUnpairedQuotes(text);
        text = Whitespace().Replace(text, " ").Trim();
        // Kokoro adds a pause and an extra sound after a closing quote or bracket that follows the
        // final punctuation; before it, the same mark is spoken cleanly.
        text = ClosersAfterEnd().Replace(text, "$2$1");
        return BracketsAsCommas(text);
    }

    /// <summary>
    /// Reads a bracketed aside as one set off by commas: Kokoro voices brackets as a murmur in
    /// the pause, and commas give the same pause cleanly. Brackets inside a word, as in f(x), and
    /// empty ones, as in Save(), are not asides.
    /// </summary>
    private static string BracketsAsCommas(string text)
    {
        text = EmptyBrackets().Replace(text, "");

        text = DropUnpaired(text, '(', ')');

        // Innermost first, until none are left, so nested brackets are not left to be voiced.
        var asides = text;
        string before;
        do
        {
            before = asides;
            asides = BracketAside().Replace(before, "$1, $2,");
        } while (asides != before);
        if (asides == text) return text;
        // Tidy the commas the asides leave next to other punctuation or at the start.
        asides = SpaceBeforeComma().Replace(asides, ",");
        asides = CommaBeforePunctuation().Replace(asides, "$1");
        return asides.TrimStart(',', ' ');
    }

    /// <summary>
    /// Removes double quote marks that have no partner in the sentence. A quote that runs over a
    /// full stop is split between two sentences, and Kokoro voices a lone closing quote as an extra
    /// sound after the sentence. Single quotes are left alone: most are apostrophes.
    /// </summary>
    private static string DropUnpairedQuotes(string text)
    {
        // Straight quotes cannot say which way they face: an odd one at the end closes a quote
        // that began in an earlier sentence; anywhere else, the first one opens one that ends later.
        if (text.Count(c => c == '"') % 2 == 1)
        {
            var trimmed = text.TrimEnd();
            var last = trimmed.LastIndexOf('"');
            var stray = last == trimmed.Length - 1 ? last : text.IndexOf('"');
            text = text.Remove(stray, 1);
        }

        return DropUnpaired(text, '“', '”');
    }

    /// <summary>Removes marks without a partner: extra openers from the start, extra closers from the end.</summary>
    private static string DropUnpaired(string text, char open, char close)
    {
        var opens = text.Count(c => c == open);
        var closes = text.Count(c => c == close);
        for (; closes > opens; closes--) text = text.Remove(text.LastIndexOf(close), 1);
        for (; opens > closes; opens--) text = text.Remove(text.IndexOf(open), 1);
        return text;
    }

    public static bool IsSpeakable(string cleaned) => cleaned.Any(char.IsLetterOrDigit);
}
