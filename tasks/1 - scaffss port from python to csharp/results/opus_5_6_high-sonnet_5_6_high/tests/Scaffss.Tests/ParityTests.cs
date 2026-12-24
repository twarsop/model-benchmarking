namespace Scaffss.Tests;

/// <summary>Compares a build with the golden output in Fixtures/parity (see the README there).</summary>
public class ParityTests
{
    private static readonly string Fixture =
        Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "parity");

    private static readonly string Expected = Path.Combine(Fixture, "expected");

    private TestSite _site = null!;

    [SetUp]
    public void SetUp() => _site = new TestSite();

    [TearDown]
    public void TearDown() => _site.Dispose();

    [Test]
    public void BuildMatchesTheGoldenOutput()
    {
        CopyFiles(Path.Combine(Fixture, "input"), _site.InputFolder);
        // git cannot store an empty directory, so the fixture's one is created here.
        Directory.CreateDirectory(Path.Combine(_site.InputFolder, "scaffold", "empty-dir"));

        _site.Build();

        Assert.That(Differences(Expected, _site.OutputFolder), Is.Empty);
        // Differences compares files only, so the directories are compared here.
        Assert.That(
            RelativeDirectories(_site.OutputFolder),
            Is.EquivalentTo(RelativeDirectories(Expected).Append("empty-dir")));
        var emptyDirectory = _site.OutputPath("empty-dir");
        Assert.That(Directory.Exists(emptyDirectory), Is.True, "empty-dir/ is missing from the output");
        Assert.That(Directory.EnumerateFileSystemEntries(emptyDirectory), Is.Empty);
    }

    // The tests below show that the comparison can fail.

    [Test]
    public void IdenticalCopyHasNoDifferences()
    {
        CopyFiles(Expected, _site.OutputFolder);

        Assert.That(Differences(Expected, _site.OutputFolder), Is.Empty);
    }

    [Test]
    public void ChangedByteIsReportedWithPathAndOffset()
    {
        CopyFiles(Expected, _site.OutputFolder);
        var bytes = _site.ReadOutputBytes("blog/post-1.html");
        bytes[10] ^= 1;
        bytes[20] ^= 1;
        File.WriteAllBytes(_site.OutputPath("blog/post-1.html"), bytes);

        Assert.That(
            Differences(Expected, _site.OutputFolder),
            Has.Count.EqualTo(1).And.Some.StartsWith("blog/post-1.html: first differs at byte offset 10 "));
    }

    [TestCase(-1)]
    [TestCase(1)]
    public void FileThatIsAPrefixOfTheOtherIsReportedAtTheShorterLength(int lengthChange)
    {
        CopyFiles(Expected, _site.OutputFolder);
        var bytes = _site.ReadOutputBytes("index.html");
        var length = bytes.Length;
        Array.Resize(ref bytes, length + lengthChange);
        File.WriteAllBytes(_site.OutputPath("index.html"), bytes);

        var offset = Math.Min(length, length + lengthChange);
        Assert.That(
            Differences(Expected, _site.OutputFolder),
            Has.Count.EqualTo(1).And.Some.StartsWith($"index.html: first differs at byte offset {offset} "));
    }

    [Test]
    public void MissingAndExtraFilesAreReported()
    {
        CopyFiles(Expected, _site.OutputFolder);
        File.Delete(_site.OutputPath("blog/2026/deep.html"));
        _site.WriteOutput("img/extra.txt", "extra");

        Assert.That(
            Differences(Expected, _site.OutputFolder),
            Is.EquivalentTo(["blog/2026/deep.html: missing from the output", "img/extra.txt: not expected"]));
    }

    [Test]
    public void EmptyExpectedFolderIsNotAMatch()
    {
        var empty = Directory.CreateDirectory(Path.Combine(_site.Root, "empty")).FullName;

        Assert.That(Differences(empty, _site.OutputFolder), Is.Not.Empty);
    }

    /// <summary>
    /// Describes every way the files under <paramref name="actualFolder"/> differ from those under
    /// <paramref name="expectedFolder"/>. An empty list means the same paths with the same bytes.
    /// </summary>
    private static List<string> Differences(string expectedFolder, string actualFolder)
    {
        var expected = RelativeFiles(expectedFolder);
        if (expected.Count == 0)
        {
            return [$"no expected files in {expectedFolder}"];
        }

        var actual = RelativeFiles(actualFolder);
        var differences = new List<string>();
        differences.AddRange(expected.Except(actual).Select(path => $"{path}: missing from the output"));
        differences.AddRange(actual.Except(expected).Select(path => $"{path}: not expected"));

        foreach (var path in expected.Intersect(actual))
        {
            var expectedBytes = File.ReadAllBytes(Path.Combine(expectedFolder, path));
            var actualBytes = File.ReadAllBytes(Path.Combine(actualFolder, path));
            if (!expectedBytes.AsSpan().SequenceEqual(actualBytes))
            {
                var offset = expectedBytes.AsSpan().CommonPrefixLength(actualBytes);
                differences.Add(
                    $"{path}: first differs at byte offset {offset} " +
                    $"(expected {expectedBytes.Length} bytes, got {actualBytes.Length})");
            }
        }

        return differences;
    }

    // Relative paths with "/" separators, in a stable order.
    private static List<string> RelativeFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)
            .ToList();

    private static List<string> RelativeDirectories(string folder) =>
        Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories)
            .Select(directory => Path.GetRelativePath(folder, directory).Replace(Path.DirectorySeparatorChar, '/'))
            .ToList();

    private static void CopyFiles(string sourceFolder, string targetFolder)
    {
        foreach (var path in RelativeFiles(sourceFolder))
        {
            var target = Path.Combine(targetFolder, path);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(sourceFolder, path), target);
        }
    }
}
