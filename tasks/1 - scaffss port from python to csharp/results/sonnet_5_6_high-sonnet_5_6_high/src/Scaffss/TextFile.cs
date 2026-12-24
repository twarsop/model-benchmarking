using System.Text;

namespace Scaffss;

/// <summary>UTF-8 text with the same newline and BOM handling as the Python generator.</summary>
internal static class TextFile
{
    // No BOM is added on write, and invalid bytes are an error rather than replaced.
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>Reads a whole file, keeping any BOM and normalising CRLF and CR to LF.</summary>
    public static string Read(string path)
    {
        var bytes = File.ReadAllBytes(path);
        try
        {
            // Unlike StreamReader, GetString does not strip a BOM.
            return Utf8.GetString(bytes)
                .Replace("\r\n", "\n", StringComparison.Ordinal)
                .Replace('\r', '\n');
        }
        catch (DecoderFallbackException e)
        {
            throw new BuildException($"{path} is not valid UTF-8: {e.Message}", e);
        }
    }

    /// <summary>Splits into lines on LF only, each line keeping its LF.</summary>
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

    public static void Write(string path, string text)
    {
        try
        {
            File.WriteAllBytes(path, Utf8.GetBytes(text));
        }
        catch (EncoderFallbackException e)
        {
            throw new BuildException($"cannot write {path} as UTF-8: {e.Message}", e);
        }
    }
}
