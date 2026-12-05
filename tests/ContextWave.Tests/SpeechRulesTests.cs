using ContextWave.Core;

namespace ContextWave.Tests;

public class SpeechRulesTests
{
    [Theory]
    [InlineData("Hello <b>there</b>.", "Hello there.")]
    [InlineData("Done \U0001F389 now ✅.", "Done now .")]
    [InlineData("Visit https://example.com/a?b=1 today.", "Visit today.")]
    [InlineData("  spaced \n\t out  ", "spaced out")]
    [InlineData("if a < b and c > d", "if a < b and c > d")]
    [InlineData("Line<br/>break </p>end <!-- note --> here", "Linebreak end here")]
    [InlineData("Use List<int> and Dictionary<string, int> here.", "Use List<int> and Dictionary<string, int> here.")]
    [InlineData("A<BR>B <Span class=\"x\">C</Span>", "AB C")]
    public void Clean_removes_unspeakable_content(string input, string expected) =>
        Assert.Equal(expected, SpeechRules.Clean(input));

    // A quote that spans sentences leaves each half with a quote mark and no partner; Kokoro
    // voices a lone closing quote as an extra sound after the sentence.
    [Theory]
    [InlineData("SQL again, to be sure.\"", "SQL again, to be sure.")]
    [InlineData("Check now: \"We moved the database.", "Check now: We moved the database.")]
    [InlineData("\"Start here.", "Start here.")]
    [InlineData("It ended there.”", "It ended there.")]
    [InlineData("He said “go now.", "He said go now.")]
    [InlineData("You should hear \"sequel\" twice.", "You should hear \"sequel\" twice.")]
    [InlineData("Say “yes” and ‘no’.", "Say “yes” and ‘no’.")]
    [InlineData("It's the users' choice.", "It's the users' choice.")]
    [InlineData("\"a\" and \"b\" then c.\"", "\"a\" and \"b\" then c.")]
    public void Clean_drops_quote_marks_without_a_partner(string input, string expected) =>
        Assert.Equal(expected, SpeechRules.Clean(input));

    // Kokoro adds a pause and an extra sound after a closing quote or bracket that follows the
    // final punctuation, paired or not; the same mark before the punctuation is spoken cleanly.
    [Theory]
    [InlineData("He said \"go home.\"", "He said \"go home\".")]
    [InlineData("'Is that a movie?'", "'Is that a movie'?")]
    [InlineData("It goes 'ess-queue-ell.'", "It goes 'ess-queue-ell'.")]
    [InlineData("He said “go home.”", "He said “go home”.")]
    [InlineData("He said ‘go home!’", "He said ‘go home’!")]
    [InlineData("See the notes [they are short.]", "See the notes [they are short].")]
    [InlineData("Wait.' he said, 'no.", "Wait.' he said, 'no.")]
    [InlineData("It's the users'.", "It's the users'.")]
    public void Clean_moves_closing_marks_before_the_final_punctuation(string input, string expected) =>
        Assert.Equal(expected, SpeechRules.Clean(input));

    // Kokoro voices brackets as a murmur in the pause; commas give the same pause cleanly.
    [Theory]
    [InlineData("See the notes (they are short.)", "See the notes, they are short.")]
    [InlineData("The tool (a small one) is fast.", "The tool, a small one, is fast.")]
    [InlineData("The tool (a small one), is fast.", "The tool, a small one, is fast.")]
    [InlineData("(Really?!)", "Really?!")]
    [InlineData("Really?!\")", "Really?!")]
    [InlineData("Done (mostly).", "Done, mostly.")]
    [InlineData("Call Save() first.", "Call Save first.")]
    [InlineData("Use f(x) here.", "Use f(x) here.")]
    [InlineData("See (the notes here.", "See the notes here.")]
    [InlineData("Nested (a (b) c) end.", "Nested, a, b, c, end.")]
    public void Clean_reads_brackets_as_commas(string input, string expected) =>
        Assert.Equal(expected, SpeechRules.Clean(input));

    [Fact]
    public void Quoted_sentences_are_spoken_with_their_quotes_before_the_full_stop()
    {
        var sentences = new MarkdownDocument().Append("\"So I tell it, 'Say SQL.' It goes 'ess-queue-ell.' Then it stops.\"");

        Assert.Equal(
            new[] { "So I tell it, 'Say SQL'.", "It goes 'ess-queue-ell'.", "Then it stops." },
            sentences.Sentences.Select(s => s.SpokenText));
    }

    [Fact]
    public void A_quote_split_across_sentences_is_spoken_without_stray_marks()
    {
        var document = new MarkdownDocument();
        var sentences = document.Append(
            "Check now: \"We moved the SQL database. SQL again, to be sure.\" You should hear \"sequel\" twice.");

        Assert.Equal(
            new[] { "Check now: We moved the SQL database.", "SQL again, to be sure.", "You should hear \"sequel\" twice." },
            sentences.Sentences.Select(s => s.SpokenText));
    }

    [Theory]
    [InlineData("Hello.", true)]
    [InlineData("42", true)]
    [InlineData("---", false)]
    [InlineData("", false)]
    public void IsSpeakable_requires_a_letter_or_digit(string input, bool expected) =>
        Assert.Equal(expected, SpeechRules.IsSpeakable(input));
}
