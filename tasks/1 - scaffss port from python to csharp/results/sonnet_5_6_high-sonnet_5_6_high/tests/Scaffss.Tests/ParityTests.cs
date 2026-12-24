namespace Scaffss.Tests;

/// <summary>Checks the build output byte for byte against the golden files in Fixtures/parity.</summary>
[TestFixture]
public sealed class ParityTests
{
    private static readonly string FixtureFolder =
        Path.Combine(TestContext.CurrentContext.TestDirectory, "Fixtures", "parity");

    private static readonly string ExpectedFolder = Path.Combine(FixtureFolder, "expected");

    // Listed here so that a fixture that isn't (fully) copied to the test folder can't pass.
    private static readonly string[] GoldenFiles =
    [
        "app.js",
        "blog/2026/deep.html",
        "blog/post-1.html",
        "bom.html",
        "crlf.html",
        "img/pixel.png",
        "index.html",
        "no-newline.html",
        "notes.txt",
        "style.css",
        "unicode.html",
    ];

    private string _root = "";

    [SetUp]
    public void SetUp() => _root = Directory.CreateTempSubdirectory("scaffss-parity-").FullName;

    [TearDown]
    public void TearDown() => Directory.Delete(_root, recursive: true);

    [TestCase("-i", "-o")]
    [TestCase("--input-folder", "--output-folder")]
    public void Build_output_is_byte_identical_to_the_golden_files(string inputFlag, string outputFlag)
    {
        var inputFolder = Path.Combine(_root, "input");
        var outputFolder = Path.Combine(_root, "output");
        CopyFolder(Path.Combine(FixtureFolder, "input"), inputFolder);
        // Git can't store an empty directory, see the fixture README.
        Directory.CreateDirectory(Path.Combine(inputFolder, "scaffold", "empty-dir"));
        var expectedFolder = Path.Combine(_root, "expected");
        CopyFolder(ExpectedFolder, expectedFolder);
        Directory.CreateDirectory(Path.Combine(expectedFolder, "empty-dir"));
        using var stderr = new StringWriter();

        var exitCode = Cli.Run([inputFlag, inputFolder, outputFlag, outputFolder], TextWriter.Null, stderr);

        Assert.That(exitCode, Is.Zero, stderr.ToString());
        var emptyFolder = Path.Combine(outputFolder, "empty-dir");
        using (Assert.EnterMultipleScope())
        {
            Assert.That(RelativeFiles(ExpectedFolder), Is.EqualTo(GoldenFiles));
            Assert.That(RelativeFiles(outputFolder), Is.EqualTo(GoldenFiles));
            Assert.That(FirstDifference(expectedFolder, outputFolder), Is.Null);
            Assert.That(Directory.Exists(emptyFolder), Is.True, "empty-dir/ is missing from the output");
        }

        Assert.That(Directory.EnumerateFileSystemEntries(emptyFolder), Is.Empty);
    }

    [Test]
    public void Comparison_reports_the_path_and_offset_of_a_changed_byte()
    {
        var mutatedFolder = Path.Combine(_root, "mutated");
        CopyFolder(ExpectedFolder, mutatedFolder);
        var mutatedFile = Path.Combine(mutatedFolder, "blog", "post-1.html");
        var bytes = File.ReadAllBytes(mutatedFile);
        bytes[7] ^= 0x01;
        File.WriteAllBytes(mutatedFile, bytes);

        Assert.That(
            FirstDifference(ExpectedFolder, mutatedFolder),
            Does.StartWith("blog/post-1.html differs at byte offset 7 "));
    }

    [Test]
    public void Comparison_reports_the_offset_where_a_shorter_file_ends()
    {
        var mutatedFolder = Path.Combine(_root, "mutated");
        CopyFolder(ExpectedFolder, mutatedFolder);
        var mutatedFile = Path.Combine(mutatedFolder, "index.html");
        var bytes = File.ReadAllBytes(mutatedFile);
        File.WriteAllBytes(mutatedFile, bytes[..^1]);

        Assert.That(
            FirstDifference(ExpectedFolder, mutatedFolder),
            Does.StartWith($"index.html differs at byte offset {bytes.Length - 1} "));
    }

    [Test]
    public void Comparison_reports_a_missing_file()
    {
        var mutatedFolder = Path.Combine(_root, "mutated");
        CopyFolder(ExpectedFolder, mutatedFolder);
        File.Delete(Path.Combine(mutatedFolder, "img", "pixel.png"));

        Assert.That(FirstDifference(ExpectedFolder, mutatedFolder), Is.EqualTo("img/pixel.png is missing"));
    }

    [TestCase("extra.html")]
    [TestCase(".hidden")]
    [TestCase("blog/.DS_Store")]
    public void Comparison_reports_an_extra_file(string relativePath)
    {
        var mutatedFolder = Path.Combine(_root, "mutated");
        CopyFolder(ExpectedFolder, mutatedFolder);
        File.WriteAllBytes(Path.Combine(mutatedFolder, relativePath), []);

        Assert.That(FirstDifference(ExpectedFolder, mutatedFolder), Is.EqualTo($"{relativePath} is unexpected"));
    }

    [Test]
    public void Comparison_reports_an_extra_empty_directory()
    {
        var mutatedFolder = Path.Combine(_root, "mutated");
        CopyFolder(ExpectedFolder, mutatedFolder);
        Directory.CreateDirectory(Path.Combine(mutatedFolder, "stray"));

        Assert.That(FirstDifference(ExpectedFolder, mutatedFolder), Is.EqualTo("stray/ is unexpected"));
    }

    /// <summary>
    /// Describes the first file or directory that's missing from, extra in, or different in
    /// the actual folder. Returns null if the two trees are the same.
    /// </summary>
    private static string? FirstDifference(string expectedFolder, string actualFolder)
    {
        var expectedEntries = RelativeEntries(expectedFolder);
        var actualEntries = RelativeEntries(actualFolder);
        foreach (var relativePath in expectedEntries)
        {
            if (!actualEntries.Contains(relativePath, StringComparer.Ordinal))
            {
                return $"{relativePath} is missing";
            }

            if (relativePath.EndsWith('/'))
            {
                continue;
            }

            var expected = File.ReadAllBytes(Path.Combine(expectedFolder, relativePath));
            var actual = File.ReadAllBytes(Path.Combine(actualFolder, relativePath));
            var offset = expected.AsSpan().CommonPrefixLength(actual);
            if (offset < expected.Length || offset < actual.Length)
            {
                return $"{relativePath} differs at byte offset {offset} " +
                    $"(expected {expected.Length} bytes, got {actual.Length})";
            }
        }

        var extra = actualEntries.Except(expectedEntries, StringComparer.Ordinal).FirstOrDefault();
        return extra is null ? null : $"{extra} is unexpected";
    }

    /// <summary>Every file and directory below the folder, hidden ones included. Directories end in '/'.</summary>
    private static string[] RelativeEntries(string folder) =>
        RelativeFiles(folder)
            .Concat(Directory.EnumerateDirectories(folder, "*", SearchOption.AllDirectories)
                .Select(directory => Path.GetRelativePath(folder, directory) + "/"))
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static string[] RelativeFiles(string folder) =>
        Directory.EnumerateFiles(folder, "*", SearchOption.AllDirectories)
            .Select(file => Path.GetRelativePath(folder, file))
            .Order(StringComparer.Ordinal)
            .ToArray();

    private static void CopyFolder(string source, string destination)
    {
        Directory.CreateDirectory(destination);
        foreach (var relativePath in RelativeFiles(source))
        {
            var target = Path.Combine(destination, relativePath);
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            File.Copy(Path.Combine(source, relativePath), target);
        }
    }
}
