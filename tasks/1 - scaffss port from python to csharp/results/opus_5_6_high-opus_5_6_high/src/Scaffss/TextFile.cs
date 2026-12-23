using System.Text;

namespace Scaffss;

/// <summary>Reads and writes text the way Python's text mode does on macOS and Linux.</summary>
internal static class TextFile
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    /// <summary>
    /// Reads a UTF-8 file with every line ending normalised to \n. A byte order mark is kept as the first
    /// character (File.ReadAllText and StreamReader would drop it).
    /// </summary>
    public static string Read(string path)
    {
        try
        {
            return Utf8.GetString(File.ReadAllBytes(path)).Replace("\r\n", "\n").Replace('\r', '\n');
        }
        catch (DecoderFallbackException exception)
        {
            throw new BuildException($"{path} is not valid UTF-8", exception);
        }
    }

    public static void Write(string path, string content) => File.WriteAllBytes(path, Utf8.GetBytes(content));

    /// <summary>Splits text into lines, each keeping its \n. The last line may not have one.</summary>
    public static IEnumerable<string> SplitLines(string text)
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
}
