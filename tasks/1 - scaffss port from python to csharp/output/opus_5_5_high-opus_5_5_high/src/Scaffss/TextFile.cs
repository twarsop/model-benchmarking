using System.Text;

namespace Scaffss;

/// <summary>Reads and writes text as the Python version did: strict UTF-8, "\n" newlines, any BOM left in place.</summary>
internal static class TextFile
{
    private static readonly UTF8Encoding Utf8 = new(encoderShouldEmitUTF8Identifier: false, throwOnInvalidBytes: true);

    public static string Read(string path)
    {
        try
        {
            // Not File.ReadAllText, which strips a BOM.
            return Utf8.GetString(File.ReadAllBytes(path)).Replace("\r\n", "\n").Replace('\r', '\n');
        }
        catch (DecoderFallbackException exception)
        {
            throw new BuildException($"{path} is not valid UTF-8", exception);
        }
    }

    /// <summary>The file's lines, each keeping its "\n" (the last line may not have one).</summary>
    public static IEnumerable<string> ReadLines(string path)
    {
        var text = Read(path);
        for (var start = 0; start < text.Length;)
        {
            var newline = text.IndexOf('\n', start);
            var end = newline < 0 ? text.Length : newline + 1;
            yield return text[start..end];
            start = end;
        }
    }

    public static void Write(string path, string text) => File.WriteAllBytes(path, Utf8.GetBytes(text));
}
