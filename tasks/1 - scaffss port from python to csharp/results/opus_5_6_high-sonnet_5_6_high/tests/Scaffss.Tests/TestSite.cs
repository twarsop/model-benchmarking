using System.Text;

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

    /// <summary>The temp folder holding both the input and output folders.</summary>
    public string Root { get; }

    public string InputFolder { get; }

    public string OutputFolder { get; }

    /// <summary>Writes a file as UTF-8 without a BOM, at a path relative to the input folder.</summary>
    public void Write(string relativePath, string content) =>
        WriteBytes(relativePath, Encoding.UTF8.GetBytes(content));

    /// <summary>Writes a file at a path relative to the input folder.</summary>
    public void WriteBytes(string relativePath, byte[] content) =>
        File.WriteAllBytes(CreateParent(InputFolder, relativePath), content);

    public void WriteConfig(string json) => Write("config.json", json);

    /// <summary>Writes a file at a path relative to the output folder, as if left by an earlier build.</summary>
    public void WriteOutput(string relativePath, string content) =>
        File.WriteAllText(CreateParent(OutputFolder, relativePath), content);

    /// <summary>Builds the site and returns the log.</summary>
    public string Build()
    {
        var log = new StringWriter();
        SiteBuilder.Build(InputFolder, OutputFolder, log);
        return log.ToString();
    }

    public string OutputPath(string relativePath) => Path.Combine(OutputFolder, relativePath);

    /// <summary>Reads an output file as UTF-8, keeping any BOM and line endings.</summary>
    public string ReadOutput(string relativePath) => Encoding.UTF8.GetString(ReadOutputBytes(relativePath));

    public byte[] ReadOutputBytes(string relativePath) => File.ReadAllBytes(OutputPath(relativePath));

    public void Dispose() => Directory.Delete(Root, recursive: true);

    private static string CreateParent(string folder, string relativePath)
    {
        var path = Path.Combine(folder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        return path;
    }
}
