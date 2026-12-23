namespace Scaffss.Tests;

public class CliTests
{
    private TestSite _site;
    private StringWriter _stdout;
    private StringWriter _stderr;

    [SetUp]
    public void SetUp()
    {
        _site = new TestSite();
        _stdout = new StringWriter();
        _stderr = new StringWriter();
    }

    [TearDown]
    public void TearDown()
    {
        _site.Dispose();
        _stdout.Dispose();
        _stderr.Dispose();
    }

    private int Run(params string[] args) => Cli.Run(args, _stdout, _stderr);

    private void AssertBadUsage(int exitCode, string expectedError) => Assert.Multiple(() =>
    {
        Assert.That(exitCode, Is.EqualTo(2));
        Assert.That(_stdout.ToString(), Is.Empty);
        Assert.That(_stderr.ToString(), Does.Contain("usage: scaffss").And.Contain(expectedError));
    });

    [TestCase("-i", "-o")]
    [TestCase("--input-folder", "--output-folder")]
    public void SuccessfulBuildReturnsZero(string inputOption, string outputOption)
    {
        _site.Write("scaffold/index.html", "<p>hi</p>\n");
        var exitCode = Run(inputOption, _site.InputFolder, outputOption, _site.OutputFolder);
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.Zero);
            Assert.That(_stdout.ToString(), Does.Contain("Constructing [1] index.html").And.Contain("Construction complete"));
            Assert.That(_stderr.ToString(), Is.Empty);
            Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>hi</p>\n"));
        });
    }

    [Test]
    public void LongOptionsAcceptAnEqualsSign()
    {
        _site.Write("scaffold/index.html", "hi");
        var exitCode = Run($"--output-folder={_site.OutputFolder}", $"--input-folder={_site.InputFolder}");
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.Zero);
            Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("hi"));
        });
    }

    [Test]
    public void FailedBuildReturnsOneAndPrintsTheMessage()
    {
        _site.Write("scaffold/index.html", "{{ missing }}\n");
        var exitCode = Run("-i", _site.InputFolder, "-o", _site.OutputFolder);
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.EqualTo(1));
            Assert.That(_stderr.ToString(), Does.Contain("Unknown variable 'missing'").And.Contain("scaffold/index.html"));
            Assert.That(_stdout.ToString(), Does.Not.Contain("Construction complete"));
        });
    }

    [Test]
    public void MissingInputFolderOptionIsBadUsage() =>
        AssertBadUsage(Run("-o", _site.OutputFolder), "-i/--input-folder");

    [Test]
    public void MissingOutputFolderOptionIsBadUsage() =>
        AssertBadUsage(Run("-i", _site.InputFolder), "-o/--output-folder");

    [Test]
    public void WatchStillNeedsBothFolders() =>
        AssertBadUsage(Run("--watch", "-i", _site.InputFolder), "-o/--output-folder");

    [Test]
    public void NoArgumentsIsBadUsage() => AssertBadUsage(Run(), "-i/--input-folder");

    [TestCase("--bogus")]
    [TestCase("stray")]
    [TestCase("--watch=yes")]
    public void UnknownArgumentIsBadUsageAndDoesNotBuild(string argument)
    {
        _site.WriteOutput("keep.html", "last build");
        AssertBadUsage(Run("-i", _site.InputFolder, "-o", _site.OutputFolder, argument), $"unknown argument: {argument}");
        Assert.That(_site.ReadOutput("keep.html"), Is.EqualTo("last build"));
    }

    [Test]
    public void OptionWithoutAValueIsBadUsage()
    {
        AssertBadUsage(Run("-i", "-o", _site.OutputFolder), "argument -i: expected a folder");
        AssertBadUsage(Run("-i", _site.InputFolder, "-o"), "argument -o: expected a folder");
        AssertBadUsage(Run("--input-folder="), "argument --input-folder: expected a folder");
    }

    [TestCase("-h")]
    [TestCase("--help")]
    public void HelpListsEveryOptionAndReturnsZero(string argument)
    {
        var exitCode = Run(argument);
        Assert.Multiple(() =>
        {
            Assert.That(exitCode, Is.Zero);
            Assert.That(_stderr.ToString(), Is.Empty);
            foreach (var option in new[] { "-i", "--input-folder", "-o", "--output-folder", "--watch", "-h", "--help" })
            {
                Assert.That(_stdout.ToString(), Does.Match($@"(?<![\w-]){option}(?![\w-])"));
            }
        });
    }
}
