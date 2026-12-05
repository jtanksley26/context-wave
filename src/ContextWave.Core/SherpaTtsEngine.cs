using SherpaOnnx;

namespace ContextWave.Core;

/// <param name="pronunciations">Respells words the voice says wrong; none when null.</param>
/// <param name="clock">For tests; the system clock when null.</param>
public sealed class SherpaTtsEngine(ModelStore store, PronunciationFile? pronunciations = null, TimeProvider? clock = null)
    : ITtsEngine, IDisposable
{
    /// <summary>
    /// How long a blend that could not be made is not tried again. Every sentence read ahead asks
    /// for it; without this each one rebuilt the blend file and reloaded the model. Play after a
    /// pause comes later than this, so it still retries.
    /// </summary>
    public static readonly TimeSpan FailedBlendRetryAfter = TimeSpan.FromSeconds(10);

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private (string ModelId, int Blend, DateTimeOffset At, Exception Error)? _failedBlend;

    private readonly SemaphoreSlim _gate = new(1, 1);
    private OfflineTts? _tts;
    private string? _loadedModelId;
    private int? _loadedBlend;
    private bool _disposed;

    public async Task<AudioClip> SynthesizeAsync(string text, VoiceSettings voice, CancellationToken ct)
    {
        await _gate.WaitAsync(ct);
        try
        {
            if (_disposed) throw new OperationCanceledException();
            return await Task.Run(() =>
            {
                ct.ThrowIfCancellationRequested();
                var (tts, speaker) = GetOrLoad(voice.ModelId, voice.SpeakerId);
                // The models garble speech above 1x (Kokoro slurs, Piper stops at about 1.5x), so
                // faster speeds come from TimeStretch.
                var audio = tts.Generate(TextToSpeak(text), Math.Min(voice.Speed, 1f), speaker);
                try
                {
                    var samples = TimeStretch.SpeedUp(audio.Samples, audio.SampleRate, voice.Speed);
                    return new AudioClip(samples, audio.SampleRate);
                }
                finally
                {
                    audio.Dispose();
                }
            }, ct);
        }
        finally
        {
            _gate.Release();
        }
    }

    public void Dispose()
    {
        // If a synthesis is still running after 10 s the process is exiting anyway;
        // leaking is safer than freeing native memory that is in use.
        if (!_gate.Wait(TimeSpan.FromSeconds(10))) return;
        try
        {
            _disposed = true;
            Unload();
        }
        finally
        {
            _gate.Release();
        }
    }

    /// <summary>The text as the voice is given it: with the pronunciation list applied.</summary>
    internal string TextToSpeak(string text) => pronunciations?.Apply(text) ?? text;

    /// <summary>
    /// The engine for a voice and the speaker number to give it. A blended voice (a speaker number
    /// past the model's own voices) needs the model loaded with that blend's voices file.
    /// </summary>
    private (OfflineTts Tts, int Speaker) GetOrLoad(string modelId, int speakerId)
    {
        var model = VoiceCatalog.Find(modelId);
        var (blend, speaker) = model.Resolve(speakerId);
        if (_tts is not null && _loadedModelId == model.Id && _loadedBlend == blend) return (_tts, speaker);
        if (blend is { } wanted && _failedBlend is { } failed && failed.ModelId == model.Id && failed.Blend == wanted
            && _clock.GetUtcNow() - failed.At < FailedBlendRetryAfter)
            throw BlendNotReady(model, wanted, failed.Error);
        if (!store.IsInstalled(model))
            throw new InvalidOperationException($"Voice not ready: the {model.DisplayName} voice is not downloaded.");

        var dir = store.GetModelDir(model);
        var incomplete = !File.Exists(Path.Combine(dir, "tokens.txt"))
                         || !Directory.Exists(Path.Combine(dir, "espeak-ng-data"))
                         || (model.Kind == "kokoro" && !File.Exists(Path.Combine(dir, VoiceBlender.SourceFile)));
        if (incomplete)
            throw new InvalidOperationException($"Voice not ready: the {model.DisplayName} voice files are incomplete.");

        var config = new OfflineTtsConfig();
        if (model.Kind == "kokoro")
        {
            config.Model.Kokoro.Model = Path.Combine(dir, model.ModelFile);
            config.Model.Kokoro.Voices = blend is { } b
                ? WriteBlend(dir, model, b)
                : Path.Combine(dir, VoiceBlender.SourceFile);
            config.Model.Kokoro.Tokens = Path.Combine(dir, "tokens.txt");
            config.Model.Kokoro.DataDir = Path.Combine(dir, "espeak-ng-data");
        }
        else
        {
            config.Model.Vits.Model = Path.Combine(dir, model.ModelFile);
            config.Model.Vits.Tokens = Path.Combine(dir, "tokens.txt");
            config.Model.Vits.DataDir = Path.Combine(dir, "espeak-ng-data");
        }
        config.Model.NumThreads = Math.Max(1, Environment.ProcessorCount / 2);
        config.Model.Provider = "cpu";

        Unload();
        try
        {
            _tts = new OfflineTts(config);
        }
        catch (Exception ex) when (blend is { } b)
        {
            throw RememberFailedBlend(model, b, ex);
        }
        _loadedModelId = model.Id;
        _loadedBlend = blend;
        return (_tts, speaker);
    }

    private string WriteBlend(string dir, VoiceModel model, int blend)
    {
        try
        {
            return VoiceBlender.WriteFile(dir, model, blend);
        }
        catch (Exception ex) when (ex is IOException or InvalidDataException or UnauthorizedAccessException or ArgumentException)
        {
            throw RememberFailedBlend(model, blend, ex);
        }
    }

    private Exception RememberFailedBlend(VoiceModel model, int blend, Exception error)
    {
        _failedBlend = (model.Id, blend, _clock.GetUtcNow(), error);
        FileLog.Write($"The {model.Blends[blend].Name} voice could not be made: {error}");
        return BlendNotReady(model, blend, error);
    }

    private static InvalidOperationException BlendNotReady(VoiceModel model, int blend, Exception error) =>
        new($"Voice not ready: the {model.Blends[blend].Name} voice could not be made. {error.Message}", error);

    /// <summary>Frees the loaded model, if any. Call under the gate.</summary>
    private void Unload()
    {
        _tts?.Dispose();
        _tts = null;
        _loadedModelId = null;
        _loadedBlend = null;
    }
}
