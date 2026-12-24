using System.Text;

namespace Scaffss;

/// <summary>UTF-8 text as the generator reads and writes it.</summary>
internal static class TextFile
{
    private static readonly UTF8Encoding Encoding = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads a file, keeping any byte order mark and normalising line endings to "\n".</summary>
    public static string Read(string path)
    {
        // Decoded from bytes because StreamReader would strip the byte order mark.
        var bytes = File.ReadAllBytes(path);
        try
        {
            return Encoding.GetString(bytes)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n');
        }
        catch (DecoderFallbackException exception)
        {
            throw new BuildException($"{path} is not valid UTF-8", exception);
        }
    }

    /// <summary>Splits text into lines which keep their "\n". The last line may not have one.</summary>
    public static IEnumerable<string> Lines(string text)
    {
        var start = 0;
        while (start < text.Length)
        {
            var newline = text.IndexOf('\n', start);
            var end = newline < 0 ? text.Length : newline + 1;
            yield return text[start..end];
            start = end;
        }
    }

    /// <summary>Writes a file as UTF-8 without adding a byte order mark.</summary>
    public static void Write(string path, string text) => File.WriteAllBytes(path, Encoding.GetBytes(text));
}
