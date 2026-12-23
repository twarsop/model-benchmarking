namespace Scaffss.Tests;

/// <summary>
/// Checks the build against golden output from the original Python implementation. See Fixtures/parity/README.md.
/// </summary>
public class ParityTests
{
    private const string EmptyFolder = "empty-dir";

    private static readonly string FixtureFolder =
        Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "parity");

    private static readonly string ExpectedFolder = Path.Combine(FixtureFolder, "expected");

    private TestSite _site;

    [SetUp]
    public void SetUp() => _site = new TestSite();

    [TearDown]
    public void TearDown() => _site.Dispose();

    [Test]
    public void FixtureBuildMatchesGoldenOutput()
    {
        CopyFolder(Path.Combine(FixtureFolder, "input"), _site.InputFolder);

        // Git can't store an empty folder, so the fixture leaves this one for the test to create
        Directory.CreateDirectory(_site.InputPath($"scaffold/{EmptyFolder}"));

        _site.Build();

        Assert.That(FindDifference(ExpectedFolder, _site.OutputFolder), Is.Null);

        // FindDifference only looks at files, so check folders too: a stray empty one would go unnoticed
        Assert.That(
            RelativeFolders(_site.OutputFolder),
            Is.EquivalentTo(RelativeFolders(ExpectedFolder).Append(EmptyFolder)));
        Assert.That(Directory.EnumerateFileSystemEntries(_site.OutputPath(EmptyFolder)), Is.Empty);
    }

    [Test]
    public void IdenticalFoldersHaveNoDifference()
    {
        CopyFolder(ExpectedFolder, _site.OutputFolder);

        Assert.That(FindDifference(ExpectedFolder, _site.OutputFolder), Is.Null);
    }

    [Test]
    public void ChangedByteIsReportedWithPathAndOffset()
    {
        CopyFolder(ExpectedFolder, _site.OutputFolder);
        var content = _site.ReadOutputBytes("blog/post-1.html");
        content[7] ^= 1;
        content[9] ^= 1;
        File.WriteAllBytes(_site.OutputPath("blog/post-1.html"), content);

        Assert.That(
            FindDifference(ExpectedFolder, _site.OutputFolder),
            Does.StartWith("blog/post-1.html differs at byte offset 7:"));
    }

    [Test]
    public void TruncatedFileIsReportedAtFirstMissingByte()
    {
        CopyFolder(ExpectedFolder, _site.OutputFolder);
        var content = _site.ReadOutputBytes("style.css");
        File.WriteAllBytes(_site.OutputPath("style.css"), content[..^1]);

        Assert.That(
            FindDifference(ExpectedFolder, _site.OutputFolder),
            Does.StartWith($"style.css differs at byte offset {content.Length - 1}:"));
    }

    [Test]
    public void MissingAndUnexpectedFilesAreReported()
    {
        CopyFolder(ExpectedFolder, _site.OutputFolder);
        File.Delete(_site.OutputPath("img/pixel.png"));
        _site.WriteOutput("blog/extra.html", "extra");

        Assert.That(
            FindDifference(ExpectedFolder, _site.OutputFolder),
            Is.EqualTo("missing files: [img/pixel.png], unexpected files: [blog/extra.html]"));
    }

    /// <summary>Describes the first difference between the files in two folders, or returns null if there is none.</summary>
    private static string? FindDifference(string expectedFolder, string actualFolder)
    {
        var expectedFiles = RelativeFiles(expectedFolder);
        var actualFiles = RelativeFiles(actualFolder);
        var missing = expectedFiles.Except(actualFiles).ToArray();
        var unexpected = actualFiles.Except(expectedFiles).ToArray();
        if (missing.Length > 0 || unexpected.Length > 0)
        {
            return $"missing files: [{string.Join(", ", missing)}], unexpected files: [{string.Join(", ", unexpected)}]";
        }

        foreach (var file in expectedFiles)
        {
            var expected = File.ReadAllBytes(Path.Combine(expectedFolder, file));
            var actual = File.ReadAllBytes(Path.Combine(actualFolder, file));
            var offset = expected.AsSpan().CommonPrefixLength(actual);
            if (offset < expected.Length || offset < actual.Length)
            {
                return $"{file} differs at byte offset {offset}: "
                    + $"expected {DescribeByte(expected, offset)}, was {DescribeByte(actual, offset)}";
            }
        }

        return null;
    }

    private static string DescribeByte(byte[] content, int offset) =>
        offset < content.Length ? $"0x{content[offset]:x2}" : "end of file";

    private static string[] RelativeFiles(string folder) =>
        RelativePaths(folder, Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories));

    private static string[] RelativeFolders(string folder) =>
        RelativePaths(folder, Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories));

    private static string[] RelativePaths(string folder, IEnumerable<string> paths) =>
        paths.Select(path => Path.GetRelativePath(folder, path).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();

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
