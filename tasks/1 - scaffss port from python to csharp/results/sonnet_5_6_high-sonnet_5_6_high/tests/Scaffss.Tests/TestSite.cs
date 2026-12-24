using System.Text;
using System.Text.Json;

namespace Scaffss.Tests;

/// <summary>A throwaway input folder (scaffold/, components/, optional config.json) and output folder.</summary>
public sealed class TestSite : IDisposable
{
    public TestSite()
    {
        Root = Directory.CreateTempSubdirectory("scaffss-test-").FullName;
        InputFolder = Path.Combine(Root, "input");
        OutputFolder = Path.Combine(Root, "output");
        Directory.CreateDirectory(Path.Combine(InputFolder, "scaffold"));
        Directory.CreateDirectory(Path.Combine(InputFolder, "components"));
        Directory.CreateDirectory(OutputFolder);
    }

    public string Root { get; }

    public string InputFolder { get; }

    public string OutputFolder { get; }

    public string InputPath(string relativePath) => Path.Combine(InputFolder, relativePath);

    public string OutputPath(string relativePath) => Path.Combine(OutputFolder, relativePath);

    /// <summary>Writes a file under the input folder as UTF-8 without a BOM.</summary>
    public void Write(string relativePath, string content) =>
        WriteBytes(relativePath, Encoding.UTF8.GetBytes(content));

    public void WriteBytes(string relativePath, byte[] content) => WriteFile(InputPath(relativePath), content);

    public void WriteConfig(object? config) => Write("config.json", JsonSerializer.Serialize(config));

    /// <summary>Writes a file under the output folder, e.g. to stand in for a stale one.</summary>
    public void WriteOutput(string relativePath, string content) =>
        WriteFile(OutputPath(relativePath), Encoding.UTF8.GetBytes(content));

    /// <summary>Builds the site and returns the log.</summary>
    public string Build()
    {
        var log = new StringWriter();
        SiteBuilder.Build(InputFolder, OutputFolder, log);
        return log.ToString();
    }

    public string ReadOutput(string relativePath) => Encoding.UTF8.GetString(ReadOutputBytes(relativePath));

    public byte[] ReadOutputBytes(string relativePath) => File.ReadAllBytes(OutputPath(relativePath));

    public void Dispose() => Directory.Delete(Root, recursive: true);

    private static void WriteFile(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }
}
