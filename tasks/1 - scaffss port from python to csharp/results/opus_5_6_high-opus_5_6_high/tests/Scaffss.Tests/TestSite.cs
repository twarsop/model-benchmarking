using System.Text;
using System.Text.Json;

namespace Scaffss.Tests;

/// <summary>A throwaway input and output folder for one test. Dispose deletes both.</summary>
public sealed class TestSite : IDisposable
{
    private readonly DirectoryInfo _root = Directory.CreateTempSubdirectory("scaffss-tests-");

    public TestSite()
    {
        InputFolder = Path.Combine(_root.FullName, "input");
        OutputFolder = Path.Combine(_root.FullName, "output");
        Directory.CreateDirectory(Path.Combine(InputFolder, "scaffold"));
        Directory.CreateDirectory(Path.Combine(InputFolder, "components"));
        Directory.CreateDirectory(OutputFolder);
    }

    public string InputFolder { get; }

    public string OutputFolder { get; }

    /// <summary>Writes a file in the input folder, e.g. "scaffold/index.html", creating folders as needed.</summary>
    public void Write(string relativePath, string content) =>
        WriteBytes(relativePath, Encoding.UTF8.GetBytes(content));

    public void WriteBytes(string relativePath, byte[] content) => WriteFile(InputPath(relativePath), content);

    /// <summary>Writes config.json by serialising the given value.</summary>
    public void WriteConfig(object? config) => Write("config.json", JsonSerializer.Serialize(config));

    /// <summary>Writes a file straight into the output folder, as if left by an earlier build.</summary>
    public void WriteOutput(string relativePath, string content) =>
        WriteFile(OutputPath(relativePath), Encoding.UTF8.GetBytes(content));

    /// <summary>Reads an output file, keeping any byte order mark as the first character.</summary>
    public string ReadOutput(string relativePath) => Encoding.UTF8.GetString(ReadOutputBytes(relativePath));

    public byte[] ReadOutputBytes(string relativePath) => File.ReadAllBytes(OutputPath(relativePath));

    public string InputPath(string relativePath) => Path.Combine(InputFolder, relativePath);

    public string OutputPath(string relativePath) => Path.Combine(OutputFolder, relativePath);

    /// <summary>Builds the site and returns what was logged.</summary>
    public string Build()
    {
        var log = new StringWriter();
        SiteBuilder.Build(InputFolder, OutputFolder, log);
        return log.ToString();
    }

    public void Dispose() => _root.Delete(recursive: true);

    private static void WriteFile(string path, byte[] content)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }
}
