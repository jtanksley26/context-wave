using System.Text;

namespace ContextWave.Core;

/// <summary>
/// Writes a file beside itself and swaps it in, so a crash or a reader never sees it half-written,
/// and a failed write leaves nothing behind.
/// </summary>
public static class AtomicFile
{
    /// <summary>The file written beside <paramref name="path"/> before it is swapped in.</summary>
    public static string TemporaryName(string path) => path + ".contextwave-tmp";

    /// <summary>Writes UTF-8 without a byte order mark unless another encoding is given.</summary>
    public static void WriteAllText(string path, string text, Encoding? encoding = null) =>
        Write(path, temporary => File.WriteAllText(temporary, text, encoding ?? new UTF8Encoding(false)));

    public static void WriteAllBytes(string path, byte[] bytes) =>
        Write(path, temporary => File.WriteAllBytes(temporary, bytes));

    private static void Write(string path, Action<string> write)
    {
        var temporary = TemporaryName(path);
        try
        {
            write(temporary);
            File.Move(temporary, path, overwrite: true);
        }
        catch
        {
            try
            {
                File.Delete(temporary);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // Still in use; the next write replaces it.
            }
            throw;
        }
    }
}
