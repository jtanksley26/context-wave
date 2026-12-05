using ContextWave.Core;

namespace ContextWave.Tests;

/// <summary>
/// Skipped unless CONTEXTWAVE_MANUAL_TESTS is set. A trait alone skips nothing: without a filter the
/// test would run, and it uses the real voices folder and the network.
/// </summary>
internal sealed class ManualFactAttribute : FactAttribute
{
    public ManualFactAttribute()
    {
        if (Environment.GetEnvironmentVariable("CONTEXTWAVE_MANUAL_TESTS") is not { Length: > 0 })
            Skip = "Set CONTEXTWAVE_MANUAL_TESTS=1 to run: it uses the real voices folder and the network.";
    }
}

public class SherpaSmokeTests
{
    [ManualFact]
    [Trait("Category", "Manual")]
    public async Task Piper_voice_downloads_and_produces_audio()
    {
        // Not AppPaths.Models: the test run redirects MDREADER_HOME to a temp folder, and a manual
        // run should install the voice where the app looks for it.
        var models = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MdReader\\models");
        var store = new ModelStore(models, new HttpClient { Timeout = TimeSpan.FromMinutes(10) });
        if (!store.IsInstalled(VoiceCatalog.Piper))
            await store.InstallAsync(VoiceCatalog.Piper, null, CancellationToken.None);

        using var engine = new SherpaTtsEngine(store);
        var clip = await engine.SynthesizeAsync(
            "Hello from Context Wave.", new VoiceSettings(VoiceCatalog.Piper.Id, 0, 1.0f), CancellationToken.None);

        Assert.True(clip.SampleRate > 0);
        Assert.True(clip.Samples.Length > clip.SampleRate / 2, "expected at least half a second of audio");
    }

    [ManualFact]
    [Trait("Category", "Manual")]
    public async Task Kokoro_speaks_with_a_blended_voice()
    {
        var models = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "MdReader\\models");
        var store = new ModelStore(models, new HttpClient { Timeout = TimeSpan.FromMinutes(30) });
        if (!store.IsInstalled(VoiceCatalog.Kokoro))
            await store.InstallAsync(VoiceCatalog.Kokoro, null, CancellationToken.None);

        using var engine = new SherpaTtsEngine(store);
        var narrator = VoiceCatalog.Kokoro.Speakers.Count;
        var clip = await engine.SynthesizeAsync(
            "Hello from Context Wave.", new VoiceSettings(VoiceCatalog.Kokoro.Id, narrator, 1.0f), CancellationToken.None);

        Assert.True(clip.Samples.Length > clip.SampleRate / 2, "expected at least half a second of audio");
        Assert.True(clip.Samples.Max(Math.Abs) > 0.01f, "expected speech, not silence");
    }

    [Fact]
    public void The_engine_speaks_the_respelled_text()
    {
        var dir = Directory.CreateTempSubdirectory("contextwave-say-").FullName;
        try
        {
            var list = new PronunciationFile(Path.Combine(dir, "pronunciations.txt"));
            list.Save("nginx = engine x");
            using var engine = new SherpaTtsEngine(new ModelStore(dir, new HttpClient()), list);

            Assert.Equal("Restart engine x.", engine.TextToSpeak("Restart nginx."));
        }
        finally
        {
            Directory.Delete(dir, recursive: true);
        }
    }

    [Fact]
    public void Without_a_list_the_engine_speaks_the_text_as_written()
    {
        using var engine = new SherpaTtsEngine(new ModelStore(Path.GetTempPath(), new HttpClient()));

        Assert.Equal("Restart nginx.", engine.TextToSpeak("Restart nginx."));
    }

    [Fact]
    public async Task Missing_model_reports_voice_not_ready()
    {
        var empty = Directory.CreateTempSubdirectory("contextwave-empty-").FullName;
        using var engine = new SherpaTtsEngine(new ModelStore(empty, new HttpClient()));

        var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.SynthesizeAsync(
            "Hi.", new VoiceSettings(VoiceCatalog.Kokoro.Id, 0, 1f), CancellationToken.None));
        Assert.Contains("not ready", ex.Message);
        Directory.Delete(empty, recursive: true);
    }

    [Fact]
    public async Task Synthesize_after_Dispose_is_cancelled()
    {
        var empty = Directory.CreateTempSubdirectory("contextwave-disposed-").FullName;
        try
        {
            var engine = new SherpaTtsEngine(new ModelStore(empty, new HttpClient()));
            engine.Dispose();
            engine.Dispose();

            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => engine.SynthesizeAsync(
                "Hi.", new VoiceSettings(VoiceCatalog.Piper.Id, 0, 1f), CancellationToken.None));
        }
        finally
        {
            Directory.Delete(empty, recursive: true);
        }
    }

    [Fact]
    public async Task Incomplete_model_folder_reports_voice_not_ready()
    {
        var root = Directory.CreateTempSubdirectory("contextwave-incomplete-").FullName;
        try
        {
            var dir = Path.Combine(root, "vits-piper-en_US-lessac-medium");
            Directory.CreateDirectory(dir);
            File.WriteAllBytes(Path.Combine(dir, "en_US-lessac-medium.onnx"), []);
            using var engine = new SherpaTtsEngine(new ModelStore(root, new HttpClient()));

            var ex = await Assert.ThrowsAsync<InvalidOperationException>(() => engine.SynthesizeAsync(
                "Hi.", new VoiceSettings(VoiceCatalog.Piper.Id, 0, 1f), CancellationToken.None));
            Assert.Contains("not ready", ex.Message);
        }
        finally
        {
            Directory.Delete(root, recursive: true);
        }
    }
}
