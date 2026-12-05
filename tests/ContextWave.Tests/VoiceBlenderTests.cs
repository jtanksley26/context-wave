using ContextWave.Core;

namespace ContextWave.Tests;

public class VoiceBlenderTests : IDisposable
{
    private readonly string _dir = Directory.CreateTempSubdirectory("contextwave-blend-").FullName;

    public void Dispose() => Directory.Delete(_dir, recursive: true);

    /// <summary>A voices file of <paramref name="speakers"/> voices; every value of voice i is i + 1.</summary>
    private static byte[] Voices(int speakers, int floatsPerVoice = 4)
    {
        var floats = new float[speakers * floatsPerVoice];
        for (var i = 0; i < floats.Length; i++) floats[i] = i / floatsPerVoice + 1;
        var bytes = new byte[floats.Length * sizeof(float)];
        Buffer.BlockCopy(floats, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    private static float[] Floats(byte[] bytes)
    {
        var floats = new float[bytes.Length / sizeof(float)];
        Buffer.BlockCopy(bytes, 0, floats, 0, bytes.Length);
        return floats;
    }

    /// <summary>A voices file where value j of voice i is i * 10 + j, so each value is different.</summary>
    private static byte[] Ramp(int speakers, int floatsPerVoice = 4)
    {
        var floats = new float[speakers * floatsPerVoice];
        for (var i = 0; i < speakers; i++)
            for (var j = 0; j < floatsPerVoice; j++)
                floats[i * floatsPerVoice + j] = i * 10 + j;
        var bytes = new byte[floats.Length * sizeof(float)];
        Buffer.BlockCopy(floats, 0, bytes, 0, bytes.Length);
        return bytes;
    }

    [Fact]
    public void Blend_mixes_each_value_with_the_same_place_in_the_other_voices()
    {
        var blend = new VoiceBlend("Mix", [new BlendPart(1, 1), new BlendPart(2, 3)]);

        var result = Floats(VoiceBlender.Blend(Ramp(3), 3, blend));

        // Value j: (1 * (10 + j) + 3 * (20 + j)) / 4 = 17.5 + j
        Assert.Equal(new[] { 17.5f, 18.5f, 19.5f, 20.5f }, result[..4]);
        Assert.Equal(Floats(Ramp(3))[4..], result[4..]);
    }

    [Fact]
    public void Blend_puts_a_weighted_average_in_place_of_voice_zero()
    {
        var blend = new VoiceBlend("Mix", [new BlendPart(0, 1), new BlendPart(2, 3)]);

        var result = Floats(VoiceBlender.Blend(Voices(3), 3, blend));

        // The same size as the original, which sherpa-onnx insists on; the other voices untouched.
        Assert.Equal(12, result.Length);
        // (1 * 1 + 3 * 3) / 4
        Assert.All(result[..4], value => Assert.Equal(2.5f, value, 5));
        Assert.Equal(Floats(Voices(3))[4..], result[4..]);
    }

    [Fact]
    public void Blend_rejects_a_file_that_does_not_split_into_whole_voices()
    {
        Assert.Throws<InvalidDataException>(() =>
            VoiceBlender.Blend(Voices(3)[..^4], 3, new VoiceBlend("A", [new BlendPart(0, 1)])));
        Assert.Throws<InvalidDataException>(() =>
            VoiceBlender.Blend([], 3, new VoiceBlend("A", [new BlendPart(0, 1)])));
    }

    [Theory]
    [InlineData(3, 1f)]
    [InlineData(-1, 1f)]
    [InlineData(0, 0f)]
    [InlineData(0, float.NaN)]
    public void Blend_rejects_a_bad_part(int speaker, float weight)
    {
        Assert.Throws<ArgumentException>(() =>
            VoiceBlender.Blend(Voices(3), 3, new VoiceBlend("A", [new BlendPart(speaker, weight)])));
    }

    [Fact]
    public void Blend_rejects_a_blend_with_no_voices()
    {
        Assert.Throws<ArgumentException>(() => VoiceBlender.Blend(Voices(3), 3, new VoiceBlend("A", [])));
    }

    [Fact]
    public void Write_file_writes_each_blend_beside_the_original_and_leaves_it_alone()
    {
        var model = VoiceCatalog.Kokoro with
        {
            Speakers = ["A", "B"],
            Blends = [new VoiceBlend("X", [new BlendPart(1, 1)]), new VoiceBlend("Y", [new BlendPart(0, 1)])],
        };
        File.WriteAllBytes(Path.Combine(_dir, VoiceBlender.SourceFile), Voices(2));

        var path = VoiceBlender.WriteFile(_dir, model, 0);
        var second = VoiceBlender.WriteFile(_dir, model, 1);

        Assert.Equal(Path.Combine(_dir, "voices-blend-0.bin"), path);
        Assert.Equal(new[] { 2f, 2, 2, 2, 2, 2, 2, 2 }, Floats(File.ReadAllBytes(path)));
        Assert.Equal(Voices(2), File.ReadAllBytes(second));
        Assert.Equal(Voices(2), File.ReadAllBytes(Path.Combine(_dir, VoiceBlender.SourceFile)));
        Assert.False(File.Exists(AtomicFile.TemporaryName(path)));
    }

    [Fact]
    public void Kokoro_lists_the_narrator_after_its_own_voices()
    {
        var kokoro = VoiceCatalog.Kokoro;

        Assert.Equal(kokoro.Speakers.Count + kokoro.Blends.Count, kokoro.SpeakerNames.Count);
        Assert.Equal("Narrator (deep, calm)", kokoro.SpeakerNames[kokoro.Speakers.Count]);
        Assert.All(kokoro.Blends.SelectMany(b => b.Parts), part =>
            Assert.InRange(part.Speaker, 0, kokoro.Speakers.Count - 1));
        Assert.Empty(VoiceCatalog.Piper.Blends);
        Assert.Equal(VoiceCatalog.Piper.Speakers, VoiceCatalog.Piper.SpeakerNames);
    }
}

public class VoiceResolveTests
{
    private static readonly VoiceModel Kokoro = VoiceCatalog.Kokoro;

    [Fact]
    public void A_model_voice_keeps_its_number_and_needs_no_blend()
    {
        Assert.Equal(new VoiceChoice(null, 0), Kokoro.Resolve(0));
        Assert.Equal(new VoiceChoice(null, 10), Kokoro.Resolve(Kokoro.Speakers.Count - 1));
    }

    [Fact]
    public void A_blend_number_maps_to_its_blend_and_the_speaker_it_replaces()
    {
        var model = Kokoro with
        {
            Blends = [new VoiceBlend("A", [new BlendPart(0, 1)]), new VoiceBlend("B", [new BlendPart(1, 1)])],
        };

        Assert.Equal(new VoiceChoice(0, VoiceBlender.Speaker), model.Resolve(model.Speakers.Count));
        Assert.Equal(new VoiceChoice(1, VoiceBlender.Speaker), model.Resolve(model.Speakers.Count + 1));
    }

    // Settings written by a newer build, or a blend since removed, must not reach the native
    // engine as a speaker number the model does not have.
    [Theory]
    [InlineData(12)]
    [InlineData(500)]
    [InlineData(-1)]
    public void A_number_the_model_does_not_have_falls_back_to_the_first_voice(int speakerId)
    {
        Assert.Equal(new VoiceChoice(null, 0), Kokoro.Resolve(speakerId));
    }

    [Fact]
    public void A_model_without_blends_falls_back_past_its_own_voices()
    {
        Assert.Equal(new VoiceChoice(null, 0), VoiceCatalog.Piper.Resolve(1));
    }
}
