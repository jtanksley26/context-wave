using System.Runtime.InteropServices;

namespace ContextWave.Core;

/// <summary>One of the model's own voices and how much of it goes into a blend.</summary>
public sealed record BlendPart(int Speaker, float Weight);

/// <summary>A voice made by averaging some of a Kokoro model's own voices.</summary>
public sealed record VoiceBlend(string Name, IReadOnlyList<BlendPart> Parts);

/// <summary>
/// Makes Kokoro voices that are not in the download. A Kokoro voices file is the voices' style
/// numbers (float32) one voice after another, all the same length, and a weighted average of
/// several voices is a new voice. sherpa-onnx refuses a file with more voices than the model
/// declares, so each blend gets its own copy of the file with the blend in place of voice
/// <see cref="Speaker"/>, and is spoken with that speaker number.
/// </summary>
public static class VoiceBlender
{
    public const string SourceFile = "voices.bin";

    /// <summary>The speaker number a blend replaces in its copy of the voices file.</summary>
    public const int Speaker = 0;

    /// <summary>The name of the voices file holding blend number <paramref name="index"/>.</summary>
    public static string FileName(int index) => $"voices-blend-{index}.bin";

    /// <summary>A copy of <paramref name="voices"/> with voice <see cref="Speaker"/> replaced by the blend.</summary>
    public static byte[] Blend(ReadOnlySpan<byte> voices, int speakerCount, VoiceBlend blend)
    {
        if (speakerCount <= 0 || voices.Length == 0 || voices.Length % (speakerCount * sizeof(float)) != 0)
            throw new InvalidDataException(
                $"The voices file ({voices.Length} bytes) does not hold {speakerCount} whole voices.");
        if (blend.Parts.Count == 0) throw new ArgumentException($"The blend {blend.Name} has no voices.");

        var total = 0f;
        foreach (var part in blend.Parts)
        {
            if (part.Speaker < 0 || part.Speaker >= speakerCount)
                throw new ArgumentException($"The blend {blend.Name} uses voice {part.Speaker}, which does not exist.");
            if (!(part.Weight > 0))
                throw new ArgumentException($"The blend {blend.Name} gives voice {part.Speaker} a weight that is not positive.");
            total += part.Weight;
        }

        var result = new float[voices.Length / sizeof(float)];
        voices.CopyTo(MemoryMarshal.AsBytes(result.AsSpan()));
        var perVoice = result.Length / speakerCount;

        var mixed = new float[perVoice];
        foreach (var part in blend.Parts)
        {
            var share = part.Weight / total;
            var from = result.AsSpan(part.Speaker * perVoice, perVoice);
            for (var i = 0; i < perVoice; i++) mixed[i] += from[i] * share;
        }
        mixed.CopyTo(result.AsSpan(Speaker * perVoice, perVoice));

        return MemoryMarshal.AsBytes(result.AsSpan()).ToArray();
    }

    /// <summary>
    /// Writes blend number <paramref name="index"/> of <paramref name="model"/> beside its
    /// <see cref="SourceFile"/>, which is left as downloaded, and returns the path. Rewritten every
    /// time, so a changed blend takes effect.
    /// </summary>
    public static string WriteFile(string modelDir, VoiceModel model, int index)
    {
        var bytes = Blend(File.ReadAllBytes(Path.Combine(modelDir, SourceFile)), model.Speakers.Count, model.Blends[index]);
        var path = Path.Combine(modelDir, FileName(index));
        var temp = path + ".tmp";
        File.WriteAllBytes(temp, bytes);
        File.Move(temp, path, overwrite: true);
        return path;
    }
}
