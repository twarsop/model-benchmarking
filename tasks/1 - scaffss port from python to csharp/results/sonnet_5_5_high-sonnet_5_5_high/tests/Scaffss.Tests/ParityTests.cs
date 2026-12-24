namespace Scaffss.Tests;

/// <summary>
/// Byte-for-byte comparison of the C# build against golden output captured from the original Python implementation.
/// See <c>Fixtures/parity/README.md</c>.
/// </summary>
[TestFixture]
public class ParityTests
{
    private const string EmptyDirectoryName = "empty-dir";

    private static string FixtureRoot =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "parity");

    private string _tempRoot = null!;

    [SetUp]
    public void CreateTempRoot() =>
        _tempRoot = Path.Combine(Path.GetTempPath(), "scaffss-parity-" + Guid.NewGuid().ToString("N"));

    [TearDown]
    public void DeleteTempRoot()
    {
        if (Directory.Exists(_tempRoot))
        {
            Directory.Delete(_tempRoot, recursive: true);
        }
    }

    [Test]
    public void BuildOutputMatchesGoldenOutputByteForByte()
    {
        var input = Path.Combine(_tempRoot, "in");
        var output = Path.Combine(_tempRoot, "out");
        CopyDirectory(Path.Combine(FixtureRoot, "input"), input);
        Directory.CreateDirectory(Path.Combine(input, "scaffold", EmptyDirectoryName));
        Directory.CreateDirectory(output);

        SiteBuilder.Build(input, output, new StringWriter());

        var failure = Compare(Path.Combine(FixtureRoot, "expected"), output);
        Assert.That(failure, Is.Null, failure);

        var emptyDir = Path.Combine(output, EmptyDirectoryName);
        Assert.That(Directory.Exists(emptyDir), Is.True, "empty-dir/ was not created in the output");
        Assert.That(Directory.EnumerateFileSystemEntries(emptyDir), Is.Empty, "empty-dir/ in the output is not empty");
    }

    [Test]
    public void ComparisonFailsWithPathAndByteOffsetWhenAFileDiffers()
    {
        var expected = Path.Combine(_tempRoot, "expected");
        var actual = Path.Combine(_tempRoot, "actual");
        CopyDirectory(Path.Combine(FixtureRoot, "expected"), expected);
        CopyDirectory(Path.Combine(FixtureRoot, "expected"), actual);
        Assert.That(Compare(expected, actual), Is.Null, "an unmodified copy must compare equal");

        const string relativePath = "blog/2026/deep.html";
        var mutatedFile = Path.Combine(actual, relativePath.Replace('/', Path.DirectorySeparatorChar));
        var bytes = File.ReadAllBytes(mutatedFile);
        Assert.That(bytes.Length, Is.GreaterThan(7));
        const int offset = 7;
        bytes[offset] ^= 0x01;
        File.WriteAllBytes(mutatedFile, bytes);

        var failure = Compare(expected, actual);

        Assert.That(failure, Is.Not.Null);
        Assert.That(failure, Does.Contain(relativePath));
        Assert.That(failure, Does.Contain($"offset {offset}"));
    }

    [Test]
    public void ComparisonFailsWhenAFileIsMissingExtraOrTruncated()
    {
        var expected = Path.Combine(_tempRoot, "expected");
        var actual = Path.Combine(_tempRoot, "actual");
        CopyDirectory(Path.Combine(FixtureRoot, "expected"), expected);
        CopyDirectory(Path.Combine(FixtureRoot, "expected"), actual);

        File.Delete(Path.Combine(actual, "notes.txt"));
        Assert.That(Compare(expected, actual), Does.Contain("notes.txt").And.Contain("missing"));

        File.Copy(Path.Combine(expected, "notes.txt"), Path.Combine(actual, "notes.txt"));
        File.WriteAllText(Path.Combine(actual, "extra.txt"), "x");
        Assert.That(Compare(expected, actual), Does.Contain("extra.txt").And.Contain("Unexpected"));

        File.Delete(Path.Combine(actual, "extra.txt"));
        var expectedLength = new FileInfo(Path.Combine(expected, "notes.txt")).Length;
        File.WriteAllBytes(Path.Combine(actual, "notes.txt"), File.ReadAllBytes(Path.Combine(expected, "notes.txt"))[..^1]);
        Assert.That(Compare(expected, actual), Does.Contain("notes.txt").And.Contain($"offset {expectedLength - 1}"));
    }

    /// <summary>
    /// Compares the files (not directories) under two folders. Returns null when the relative file sets are equal and every
    /// file is byte-identical, otherwise a description of the first difference found, including the path and the first
    /// differing byte offset.
    /// </summary>
    internal static string? Compare(string expectedFolder, string actualFolder)
    {
        var expectedFiles = RelativeFiles(expectedFolder);
        var actualFiles = RelativeFiles(actualFolder);

        var missing = expectedFiles.Except(actualFiles).ToArray();
        if (missing.Length > 0)
        {
            return $"File missing from output: {string.Join(", ", missing)}";
        }

        var unexpected = actualFiles.Except(expectedFiles).ToArray();
        if (unexpected.Length > 0)
        {
            return $"Unexpected file in output: {string.Join(", ", unexpected)}";
        }

        foreach (var relative in expectedFiles)
        {
            var native = relative.Replace('/', Path.DirectorySeparatorChar);
            var expectedBytes = File.ReadAllBytes(Path.Combine(expectedFolder, native));
            var actualBytes = File.ReadAllBytes(Path.Combine(actualFolder, native));

            var common = Math.Min(expectedBytes.Length, actualBytes.Length);
            var offset = 0;
            while (offset < common && expectedBytes[offset] == actualBytes[offset])
            {
                offset++;
            }

            if (offset < common)
            {
                return $"{relative}: first difference at byte offset {offset} " +
                       $"(expected 0x{expectedBytes[offset]:X2}, got 0x{actualBytes[offset]:X2})";
            }

            if (expectedBytes.Length != actualBytes.Length)
            {
                return $"{relative}: first difference at byte offset {common} " +
                       $"(expected length {expectedBytes.Length}, got length {actualBytes.Length})";
            }
        }

        return null;
    }

    private static string[] RelativeFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(p => Path.GetRelativePath(folder, p).Replace(Path.DirectorySeparatorChar, '/'))
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var directory in Directory.EnumerateDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, directory)));
        }

        foreach (var file in Directory.EnumerateFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)));
        }
    }
}
