using System.Text.Json;

namespace Scaffss.Tests;

/// <summary>A throwaway site: a temp input folder (scaffold/ and components/) and an empty output folder.</summary>
public sealed class TestSite : IDisposable
{
    private readonly string _root = Directory.CreateTempSubdirectory("scaffss-tests-").FullName;

    public TestSite()
    {
        InputFolder = Path.Combine(_root, "input");
        OutputFolder = Path.Combine(_root, "output");
        Directory.CreateDirectory(Path.Combine(InputFolder, "scaffold"));
        Directory.CreateDirectory(Path.Combine(InputFolder, "components"));
        Directory.CreateDirectory(OutputFolder);
    }

    public string InputFolder { get; }

    public string OutputFolder { get; }

    /// <summary>The full path of something in the input folder, e.g. "scaffold/index.html".</summary>
    public string InputPath(string relativePath) => Path.Combine(InputFolder, relativePath);

    /// <summary>The full path of something in the output folder, e.g. "index.html".</summary>
    public string OutputPath(string relativePath) => Path.Combine(OutputFolder, relativePath);

    /// <summary>Writes a file in the input folder as UTF-8 without a BOM, creating its folder if needed.</summary>
    public void Write(string relativePath, string content) => WriteTo(InputPath(relativePath), content);

    public void WriteBytes(string relativePath, byte[] content) => File.WriteAllBytes(InputPath(relativePath), content);

    public void WriteConfig(object config) => Write("config.json", JsonSerializer.Serialize(config));

    /// <summary>Writes a file straight into the output folder, as if left by an earlier build.</summary>
    public void WriteOutput(string relativePath, string content) => WriteTo(OutputPath(relativePath), content);

    public string ReadOutput(string relativePath) => File.ReadAllText(OutputPath(relativePath));

    public byte[] ReadOutputBytes(string relativePath) => File.ReadAllBytes(OutputPath(relativePath));

    public void Dispose() => Directory.Delete(_root, recursive: true);

    private static void WriteTo(string path, string content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content);
    }
}
