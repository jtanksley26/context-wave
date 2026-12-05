using ContextWave.Core;

namespace ContextWave.Tests;

public class PronunciationsTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("contextwave-say-").FullName;
    private string File_ => Path.Combine(_dir, "pronunciations.txt");

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    [Fact]
    public void Replaces_whole_words_only()
    {
        var say = Pronunciations.Parse("nginx = engine x");

        Assert.Equal("Run engine x, not nginxd.", say.Apply("Run nginx, not nginxd."));
    }

    [Fact]
    public void A_lowercase_word_matches_any_case()
    {
        var say = Pronunciations.Parse("kokoro = koh-koh-roh");

        Assert.Equal("koh-koh-roh and koh-koh-roh", say.Apply("Kokoro and KOKORO"));
    }

    [Fact]
    public void A_word_with_capitals_matches_only_that_case()
    {
        var say = Pronunciations.Parse("US = U S");

        Assert.Equal("Tell us about the U S.", say.Apply("Tell us about the US."));
    }

    [Fact]
    public void Handles_symbols_and_phrases_and_prefers_the_longest()
    {
        var say = Pronunciations.Parse("""
            C# = C sharp
            C = see
            Visual Studio Code = V S Code
            Visual Studio = V S
            """);

        Assert.Equal("C sharp in V S Code, not V S, in see.",
            say.Apply("C# in Visual Studio Code, not Visual Studio, in C."));
    }

    [Fact]
    public void Does_not_replace_inside_a_replacement()
    {
        var say = Pronunciations.Parse("""
            SQL = sequel
            sequel = the next one
            """);

        Assert.Equal("sequel", say.Apply("SQL"));
    }

    [Fact]
    public void Skips_comments_blank_lines_and_lines_without_both_sides()
    {
        var say = Pronunciations.Parse("""
            # a comment

            no equals sign
            = nothing on the left
            empty =
            gif = jif
            """);

        Assert.Equal(1, say.Count);
        Assert.Equal("jif", say.Apply("gif"));
    }

    [Fact]
    public void An_empty_list_changes_nothing()
    {
        Assert.Equal("Hello.", Pronunciations.Empty.Apply("Hello."));
    }

    [Fact]
    public void The_file_is_created_with_the_default_words_when_missing()
    {
        var file = new PronunciationFile(File_);

        Assert.Equal("The A P I returns jay-son.", file.Apply("The API returns JSON."));
        Assert.True(File.Exists(File_));
        Assert.Equal("Use C sharp and dot net.", Pronunciations.Parse(File.ReadAllText(File_)).Apply("Use C# and .NET."));
    }

    [Fact]
    public void An_existing_file_is_never_replaced_by_the_defaults()
    {
        File.WriteAllText(File_, "gif = jif");

        var file = new PronunciationFile(File_);
        file.EnsureExists();

        Assert.Equal("The API is a jif.", file.Apply("The API is a gif."));
        Assert.Equal("gif = jif", File.ReadAllText(File_));
    }

    [Theory]
    [InlineData("Build it with .NET in C# or C++.", "Build it with dot net in C sharp or C plus plus.")]
    [InlineData("Run sudo kubectl from the CLI.", "Run soo-doo cube control from the C L I.")]
    [InlineData("A regex, an enum and a tuple.", "A rej-ex, an ee-num and a too-pul.")]
    [InlineData("Read the README, then save the YAML.", "Read the read me, then save the yam-ul.")]
    [InlineData("Use async OAuth in the GUI with npm.", "Use ay-sink oh-auth in the gooey with N P M.")]
    public void The_default_words_are_respelled(string written, string spoken) =>
        Assert.Equal(spoken, Pronunciations.Parse(PronunciationFile.Template).Apply(written));

    [Fact]
    public void The_file_is_read_again_after_it_changes()
    {
        File.WriteAllText(File_, "gif = jif");
        var file = new PronunciationFile(File_);
        Assert.Equal("jif", file.Apply("gif"));

        File.WriteAllText(File_, "gif = gift");
        File.SetLastWriteTimeUtc(File_, DateTime.UtcNow.AddSeconds(5));

        Assert.Equal("gift", file.Apply("gif"));
    }

    [Fact]
    public void Saved_text_is_used_for_the_next_sentence()
    {
        var file = new PronunciationFile(File_);
        Assert.Equal("gif", file.Apply("gif"));

        var before = File.GetLastWriteTimeUtc(File_);
        file.Save("gif = jif");
        // The same timestamp as before: only Save itself can tell the list to read the file again.
        File.SetLastWriteTimeUtc(File_, before);

        Assert.Equal("gif = jif", file.ReadText());
        Assert.Equal("jif", file.Apply("gif"));
        Assert.False(File.Exists(AtomicFile.TemporaryName(File_)));
    }

    [Fact]
    public void Read_text_makes_the_default_file_first()
    {
        var text = new PronunciationFile(File_).ReadText();

        Assert.Equal(PronunciationFile.Template.ReplaceLineEndings(), text);
    }

    [Fact]
    public void A_failed_read_keeps_the_last_list()
    {
        File.WriteAllText(File_, "gif = jif");
        var file = new PronunciationFile(File_);
        Assert.Equal("jif", file.Apply("gif"));

        File.WriteAllText(File_, "gif = gift");
        File.SetLastWriteTimeUtc(File_, DateTime.UtcNow.AddSeconds(5));
        using (new FileStream(File_, FileMode.Open, FileAccess.Read, FileShare.None))
            Assert.Equal("jif", file.Apply("gif"));

        Assert.Equal("gift", file.Apply("gif"));
    }

    [Fact]
    public void Case_rules_hold_for_each_word_in_a_mixed_list()
    {
        var say = Pronunciations.Parse("""
            kokoro = koh-koh-roh
            US = U S
            IT = I T
            """);

        Assert.Equal("koh-koh-roh and koh-koh-roh: tell us, the U S, and it is I T.",
            say.Apply("Kokoro and KOKORO: tell us, the US, and it is IT."));
    }

    [Fact]
    public void The_first_of_two_lines_for_the_same_word_wins()
    {
        Assert.Equal("jif", Pronunciations.Parse("gif = jif" + Environment.NewLine + "gif = gift").Apply("gif"));
    }

    [Fact]
    public void A_file_that_cannot_be_read_changes_nothing()
    {
        Directory.CreateDirectory(File_);

        Assert.Equal("gif", new PronunciationFile(File_).Apply("gif"));
    }
}
