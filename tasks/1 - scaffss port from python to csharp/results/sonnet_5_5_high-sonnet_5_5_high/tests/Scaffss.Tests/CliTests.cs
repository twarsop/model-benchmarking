namespace Scaffss.Tests;

[TestFixture]
public class CliTests
{
    private TestSite _site = null!;
    private StringWriter _stdout = null!;
    private StringWriter _stderr = null!;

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

    [TestCase("--help")]
    [TestCase("-h")]
    public void HelpListsEveryOptionAndReturnsZero(string flag)
    {
        var code = Run(flag);

        Assert.That(code, Is.EqualTo(0));
        Assert.That(_stderr.ToString(), Is.Empty);
        var help = _stdout.ToString();
        foreach (var expected in new[] { "-i", "--input-folder", "-o", "--output-folder", "--watch", "-h", "--help" })
        {
            Assert.That(help, Does.Contain(expected));
        }
    }

    [Test]
    public void HelpWinsEvenWithOtherArguments()
    {
        Assert.That(Run("-i", _site.InputFolder, "--help"), Is.EqualTo(0));
        Assert.That(_stdout.ToString(), Does.Contain("--watch"));
    }

    [Test]
    public void SuccessfulBuildReturnsZeroAndLogsToStdout()
    {
        _site.Write("scaffold/index.html", "<p>hi</p>\n");

        var code = Run("-i", _site.InputFolder, "-o", _site.OutputFolder);

        Assert.That(code, Is.EqualTo(0));
        Assert.That(_stderr.ToString(), Is.Empty);
        Assert.That(_stdout.ToString(), Does.Contain("Constructing [1] index.html"));
        Assert.That(_stdout.ToString(), Does.Contain("Construction complete"));
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>hi</p>\n"));
    }

    [Test]
    public void LongOptionsAndEqualsFormAreAccepted()
    {
        _site.Write("scaffold/index.html", "x\n");

        var code = Run("--input-folder", _site.InputFolder, "--output-folder=" + _site.OutputFolder);

        Assert.That(code, Is.EqualTo(0));
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("x\n"));
    }

    [Test]
    public void AttachedShortOptionValuesAreAccepted()
    {
        _site.Write("scaffold/index.html", "x\n");

        var code = Run("-i" + _site.InputFolder, "-o" + _site.OutputFolder);

        Assert.That(code, Is.EqualTo(0));
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("x\n"));
    }

    [Test]
    public void BuildErrorReturnsOneWithMessageOnStderr()
    {
        _site.Write("scaffold/index.html", "{{ missing }}\n");

        var code = Run("-i", _site.InputFolder, "-o", _site.OutputFolder);

        Assert.That(code, Is.EqualTo(1));
        Assert.That(_stderr.ToString(), Does.Contain("Unknown variable 'missing'"));
        Assert.That(_stdout.ToString(), Does.Not.Contain("Construction complete"));
    }

    [Test]
    public void MissingInputFolderReturnsTwoWithUsage()
    {
        var code = Run("-o", _site.OutputFolder);

        Assert.That(code, Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("usage:"));
        Assert.That(_stderr.ToString(), Does.Contain("-i"));
        Assert.That(_stdout.ToString(), Is.Empty);
    }

    [Test]
    public void MissingOutputFolderReturnsTwoWithUsage()
    {
        var code = Run("-i", _site.InputFolder);

        Assert.That(code, Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("usage:"));
        Assert.That(_stderr.ToString(), Does.Contain("-o"));
        Assert.That(_stdout.ToString(), Is.Empty);
    }

    [Test]
    public void NoArgumentsReturnsTwoWithUsage()
    {
        Assert.That(Run(), Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("usage:"));
    }

    [Test]
    public void UnknownArgumentReturnsTwoWithUsage()
    {
        var code = Run("-i", _site.InputFolder, "-o", _site.OutputFolder, "--bogus");

        Assert.That(code, Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("usage:"));
        Assert.That(_stderr.ToString(), Does.Contain("--bogus"));
    }

    [Test]
    public void UnexpectedPositionalArgumentReturnsTwo()
    {
        Assert.That(Run("-i", _site.InputFolder, "-o", _site.OutputFolder, "extra"), Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("usage:"));
    }

    [TestCase("-i")]
    [TestCase("-o")]
    public void OptionWithoutValueReturnsTwo(string option)
    {
        Assert.That(Run(option), Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("usage:"));
    }

    [Test]
    public void OptionFollowedByAnotherOptionReturnsTwo()
    {
        Assert.That(Run("-i", "-o", _site.OutputFolder), Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("usage:"));
    }

    [Test]
    public void ErrorsDoNotBuildAnything()
    {
        _site.Write("scaffold/index.html", "x\n");
        _site.WriteOutput("stale.html", "old");

        Run("-i", _site.InputFolder, "--bogus");

        Assert.That(_site.OutputEntries(), Is.EqualTo(new[] { "stale.html" }));
    }

    [Test]
    public void WatchStillRequiresInputAndOutput()
    {
        Assert.That(Run("--watch"), Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("usage:"));
    }
}
