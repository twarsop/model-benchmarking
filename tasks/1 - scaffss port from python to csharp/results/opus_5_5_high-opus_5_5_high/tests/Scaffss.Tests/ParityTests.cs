namespace Scaffss.Tests;

/// <summary>Compares the build with output captured from the Python version; see Fixtures/parity/README.md.</summary>
public class ParityTests
{
    // Git can't store an empty folder, so it's missing from the fixture.
    private const string EmptyFolder = "empty-dir";

    private static string Fixture =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "parity");

    private static string Expected => Path.Combine(Fixture, "expected");

    private TestSite _site;

    [SetUp]
    public void SetUp() => _site = new TestSite();

    [TearDown]
    public void TearDown() => _site.Dispose();

    [Test]
    public void BuildMatchesThePythonOutput()
    {
        CopyFolder(Path.Combine(Fixture, "input"), _site.InputFolder);
        Directory.CreateDirectory(_site.InputPath($"scaffold/{EmptyFolder}"));

        SiteBuilder.Build(_site.InputFolder, _site.OutputFolder, TextWriter.Null);

        Assert.That(RelativeFiles(Expected), Is.Not.Empty);
        Assert.That(Differences(Expected, _site.OutputFolder), Is.Empty);
        Assert.That(
            RelativeFolders(_site.OutputFolder),
            Is.EquivalentTo(RelativeFolders(Expected).Append(EmptyFolder)));
        Assert.That(Directory.GetFileSystemEntries(_site.OutputPath(EmptyFolder)), Is.Empty);
    }

    [Test]
    public void ChangedByteIsReportedWithItsPathAndOffset()
    {
        CopyFolder(Expected, _site.OutputFolder);
        Assert.That(Differences(Expected, _site.OutputFolder), Is.Empty);
        var bytes = _site.ReadOutputBytes("blog/post-1.html");
        bytes[42] ^= 1;
        bytes[50] ^= 1;
        File.WriteAllBytes(_site.OutputPath("blog/post-1.html"), bytes);

        Assert.That(
            Differences(Expected, _site.OutputFolder),
            Is.EqualTo(new[] { "blog/post-1.html: first difference at byte 42" }));
    }

    [Test]
    public void TruncatedFileIsReportedWithItsPathAndOffset()
    {
        CopyFolder(Expected, _site.OutputFolder);
        var bytes = _site.ReadOutputBytes("index.html");
        File.WriteAllBytes(_site.OutputPath("index.html"), bytes[..^1]);

        Assert.That(
            Differences(Expected, _site.OutputFolder),
            Is.EqualTo(new[] { $"index.html: first difference at byte {bytes.Length - 1}" }));
    }

    [Test]
    public void MissingAndExtraFilesAreReported()
    {
        CopyFolder(Expected, _site.OutputFolder);
        File.Delete(_site.OutputPath("app.js"));
        _site.WriteOutput("blog/extra.html", "extra");

        Assert.That(
            Differences(Expected, _site.OutputFolder),
            Is.EqualTo(new[] { "app.js: missing", "blog/extra.html: not expected" }));
    }

    /// <summary>One message per file that isn't the same, byte for byte, in both folders.</summary>
    private static List<string> Differences(string expectedFolder, string actualFolder)
    {
        var expectedFiles = RelativeFiles(expectedFolder);
        var actualFiles = RelativeFiles(actualFolder);
        var differences = new List<string>();

        foreach (var file in expectedFiles.Union(actualFiles).Order(StringComparer.Ordinal))
        {
            if (!actualFiles.Contains(file))
            {
                differences.Add($"{file}: missing");
            }
            else if (!expectedFiles.Contains(file))
            {
                differences.Add($"{file}: not expected");
            }
            else
            {
                var expected = File.ReadAllBytes(Path.Combine(expectedFolder, file));
                var actual = File.ReadAllBytes(Path.Combine(actualFolder, file));
                if (!expected.AsSpan().SequenceEqual(actual))
                {
                    // When one file is the start of the other, this is the shorter one's length.
                    var offset = expected.AsSpan().CommonPrefixLength(actual);
                    differences.Add($"{file}: first difference at byte {offset}");
                }
            }
        }

        return differences;
    }

    /// <summary>The path of every file below the folder, with "/" separators on every platform.</summary>
    private static HashSet<string> RelativeFiles(string folder) =>
        RelativePaths(folder, Directory.GetFiles(folder, "*", SearchOption.AllDirectories));

    /// <summary>The path of every folder below the folder, empty or not.</summary>
    private static HashSet<string> RelativeFolders(string folder) =>
        RelativePaths(folder, Directory.GetDirectories(folder, "*", SearchOption.AllDirectories));

    private static HashSet<string> RelativePaths(string folder, IEnumerable<string> paths) =>
        paths.Select(path => Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/')).ToHashSet();

    private static void CopyFolder(string source, string destination)
    {
        foreach (var file in RelativeFiles(source))
        {
            var target = Path.Combine(destination, file);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(source, file), target);
        }
    }
}
