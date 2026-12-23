using System.Text;

namespace Scaffss.Tests;

/// <summary>A throwaway input/output folder pair for building sites in tests.</summary>
public sealed class TestSite : IDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(false);

    public TestSite()
    {
        Root = Path.Combine(Path.GetTempPath(), "scaffss-tests-" + Guid.NewGuid().ToString("N"));
        Input = Path.Combine(Root, "input");
        Output = Path.Combine(Root, "output");
        Directory.CreateDirectory(Path.Combine(Input, "scaffold"));
        Directory.CreateDirectory(Path.Combine(Input, "components"));
        Directory.CreateDirectory(Output);
    }

    public string Root { get; }
    public string Input { get; }
    public string Output { get; }

    /// <summary>Writes a file under the input folder (e.g. "scaffold/index.html"), creating directories.</summary>
    public void Write(string relativePath, string content)
    {
        var path = Path.Combine(Input, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, Utf8NoBom.GetBytes(content));
    }

    public void WriteBytes(string relativePath, byte[] content)
    {
        var path = Path.Combine(Input, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    /// <summary>Writes config.json with the given raw JSON text.</summary>
    public void WriteConfig(string json) => Write("config.json", json);

    /// <summary>Reads an output file as UTF-8, keeping any BOM.</summary>
    public string ReadOutput(string relativePath) =>
        Utf8NoBom.GetString(ReadOutputBytes(relativePath));

    public byte[] ReadOutputBytes(string relativePath) =>
        File.ReadAllBytes(Path.Combine(Output, relativePath));

    public bool OutputExists(string relativePath)
    {
        var path = Path.Combine(Output, relativePath);
        return File.Exists(path) || Directory.Exists(path);
    }

    /// <summary>Runs SiteBuilder.Build and returns the log text.</summary>
    public string Build()
    {
        var log = new StringWriter();
        SiteBuilder.Build(Input, Output, log);
        return log.ToString();
    }

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, true);
        }
        catch (IOException)
        {
        }
    }
}
