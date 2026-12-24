using System.Text;

namespace Scaffss.Tests;

/// <summary>
/// A throwaway site on disk: a temp input folder (<c>scaffold/</c>, <c>components/</c>, optional <c>config.json</c>)
/// and an output folder. Everything is deleted on dispose.
/// </summary>
public sealed class TestSite : IDisposable
{
    private static readonly UTF8Encoding Utf8NoBom = new(encoderShouldEmitUTF8Identifier: false);

    /// <summary>The temp directory that holds the whole site.</summary>
    public string Root { get; }

    public string InputFolder { get; }

    public string OutputFolder { get; }

    /// <param name="outputInsideInput">Put the output folder inside the input folder instead of next to it.</param>
    /// <param name="createOutputFolder">Create the (empty) output folder up front.</param>
    public TestSite(bool outputInsideInput = false, bool createOutputFolder = true)
    {
        Root = Path.Combine(Path.GetTempPath(), "scaffss-tests-" + Guid.NewGuid().ToString("N"));
        InputFolder = Path.Combine(Root, "input");
        OutputFolder = outputInsideInput ? Path.Combine(InputFolder, "output") : Path.Combine(Root, "output");

        Directory.CreateDirectory(Path.Combine(InputFolder, "scaffold"));
        Directory.CreateDirectory(Path.Combine(InputFolder, "components"));
        if (createOutputFolder)
        {
            Directory.CreateDirectory(OutputFolder);
        }
    }

    /// <summary>Writes a UTF-8 (no BOM) text file under the input folder, creating directories as needed.</summary>
    public void Write(string relativePath, string content) => WriteBytes(relativePath, Utf8NoBom.GetBytes(content));

    /// <summary>Writes raw bytes to a file under the input folder, creating directories as needed.</summary>
    public void WriteBytes(string relativePath, byte[] content)
    {
        var path = Path.Combine(InputFolder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllBytes(path, content);
    }

    /// <summary>Writes <c>config.json</c> with the given raw JSON text.</summary>
    public void WriteConfig(string json) => Write("config.json", json);

    /// <summary>Creates an (empty) directory under the input folder.</summary>
    public void CreateInputDirectory(string relativePath) =>
        Directory.CreateDirectory(Path.Combine(InputFolder, relativePath));

    /// <summary>Writes a file directly into the output folder (e.g. to check a build wipes it).</summary>
    public void WriteOutput(string relativePath, string content)
    {
        var path = Path.Combine(OutputFolder, relativePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        File.WriteAllText(path, content, Utf8NoBom);
    }

    /// <summary>Creates an (empty) directory in the output folder.</summary>
    public void CreateOutputDirectory(string relativePath) =>
        Directory.CreateDirectory(Path.Combine(OutputFolder, relativePath));

    /// <summary>Runs <see cref="SiteBuilder.Build"/> and returns what it logged.</summary>
    public string Build()
    {
        var log = new StringWriter();
        SiteBuilder.Build(InputFolder, OutputFolder, log);
        return log.ToString();
    }

    /// <summary>Reads an output file as UTF-8 without stripping a BOM.</summary>
    public string ReadOutput(string relativePath) => Utf8NoBom.GetString(ReadOutputBytes(relativePath));

    public byte[] ReadOutputBytes(string relativePath) => File.ReadAllBytes(Path.Combine(OutputFolder, relativePath));

    public bool OutputFileExists(string relativePath) => File.Exists(Path.Combine(OutputFolder, relativePath));

    public bool OutputDirectoryExists(string relativePath = "") => Directory.Exists(Path.Combine(OutputFolder, relativePath));

    /// <summary>Every file and directory under the output folder, relative, using '/' separators, sorted.</summary>
    public string[] OutputEntries() =>
        Directory.Exists(OutputFolder)
            ? Directory.EnumerateFileSystemEntries(OutputFolder, "*", SearchOption.AllDirectories)
                .Select(p => Path.GetRelativePath(OutputFolder, p).Replace(Path.DirectorySeparatorChar, '/'))
                .Order(StringComparer.Ordinal)
                .ToArray()
            : [];

    public void Dispose()
    {
        try
        {
            Directory.Delete(Root, recursive: true);
        }
        catch (DirectoryNotFoundException)
        {
        }
    }
}
