namespace Scaffss.Tests;

[TestFixture]
public class ParityTests
{
    private string _root = null!;

    [SetUp]
    public void SetUp()
    {
        _root = Path.Combine(Path.GetTempPath(), "scaffss-parity-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_root);
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            Directory.Delete(_root, true);
        }
        catch (IOException)
        {
        }
    }

    private static string FixtureDir(string name) =>
        Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "parity", name);

    private static void CopyDirectory(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var dir in Directory.GetDirectories(source, "*", SearchOption.AllDirectories))
        {
            Directory.CreateDirectory(Path.Combine(destination, Path.GetRelativePath(source, dir)));
        }
        foreach (var file in Directory.GetFiles(source, "*", SearchOption.AllDirectories))
        {
            File.Copy(file, Path.Combine(destination, Path.GetRelativePath(source, file)));
        }
    }

    private static List<string> RelativeFiles(string folder) =>
        Directory.GetFiles(folder, "*", SearchOption.AllDirectories)
            .Select(f => Path.GetRelativePath(folder, f).Replace('\\', '/'))
            .OrderBy(f => f, StringComparer.Ordinal)
            .ToList();

    /// <summary>
    /// Compares the file sets and bytes of two folders. Returns null when identical, otherwise a
    /// message naming the path and, for content differences, the first differing byte offset.
    /// </summary>
    internal static string? CompareFolders(string expected, string actual)
    {
        var expectedFiles = RelativeFiles(expected);
        var actualFiles = RelativeFiles(actual);
        var missing = expectedFiles.Except(actualFiles).ToList();
        var extra = actualFiles.Except(expectedFiles).ToList();
        if (missing.Count > 0 || extra.Count > 0)
        {
            return $"File sets differ. Missing: [{string.Join(", ", missing)}] Unexpected: [{string.Join(", ", extra)}]";
        }

        foreach (var path in expectedFiles)
        {
            var e = File.ReadAllBytes(Path.Combine(expected, path));
            var a = File.ReadAllBytes(Path.Combine(actual, path));
            var common = Math.Min(e.Length, a.Length);
            for (var i = 0; i < common; i++)
            {
                if (e[i] != a[i])
                {
                    return $"{path}: first difference at byte offset {i} (expected 0x{e[i]:X2}, actual 0x{a[i]:X2})";
                }
            }
            if (e.Length != a.Length)
            {
                return $"{path}: first difference at byte offset {common} (expected length {e.Length}, actual length {a.Length})";
            }
        }
        return null;
    }

    [Test]
    public void BuildOutputMatchesGoldenExpected()
    {
        var input = Path.Combine(_root, "input");
        var output = Path.Combine(_root, "output");
        CopyDirectory(FixtureDir("input"), input);
        Directory.CreateDirectory(Path.Combine(input, "scaffold", "empty-dir"));
        Directory.CreateDirectory(output);

        SiteBuilder.Build(input, output, new StringWriter());

        var emptyDir = Path.Combine(output, "empty-dir");
        Assert.That(Directory.Exists(emptyDir), Is.True, "empty-dir/ should exist in the output");
        Assert.That(Directory.GetFileSystemEntries(emptyDir), Is.Empty, "empty-dir/ should be empty");

        Assert.That(CompareFolders(FixtureDir("expected"), output), Is.Null);
    }

    [Test]
    public void ComparisonReportsPathAndFirstDifferingOffset()
    {
        var expected = FixtureDir("expected");
        var mutated = Path.Combine(_root, "mutated");
        CopyDirectory(expected, mutated);

        var target = RelativeFiles(mutated).First(f => new FileInfo(Path.Combine(mutated, f)).Length > 3);
        var file = Path.Combine(mutated, target);
        var bytes = File.ReadAllBytes(file);
        bytes[3] ^= 0xFF;
        File.WriteAllBytes(file, bytes);

        var message = CompareFolders(expected, mutated);

        Assert.That(message, Is.Not.Null);
        Assert.That(message, Does.Contain(target));
        Assert.That(message, Does.Contain("byte offset 3"));
    }

    [Test]
    public void ComparisonReportsFileSetDifferences()
    {
        var expected = FixtureDir("expected");
        var mutated = Path.Combine(_root, "mutated");
        CopyDirectory(expected, mutated);
        File.WriteAllText(Path.Combine(mutated, "extra.txt"), "x");

        Assert.That(CompareFolders(expected, mutated), Does.Contain("extra.txt"));
    }
}
