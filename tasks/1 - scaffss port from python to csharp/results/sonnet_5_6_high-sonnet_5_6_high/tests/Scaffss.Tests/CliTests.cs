namespace Scaffss.Tests;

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

    [TestCase("-h")]
    [TestCase("--help")]
    public void HelpListsEveryOptionOnStdout(string flag)
    {
        Assert.That(Run(flag), Is.Zero);
        foreach (var option in new[] { "-h", "--help", "-i", "--input-folder", "-o", "--output-folder", "--watch" })
        {
            Assert.That(_stdout.ToString(), Does.Contain(option));
        }

        Assert.That(_stderr.ToString(), Is.Empty);
    }

    [Test]
    public void HelpPairsEachShortOptionWithItsLongName()
    {
        // "-i" and "-o" are also substrings of the long names, so look for the short forms by themselves.
        Assert.That(Run("--help"), Is.Zero);
        Assert.That(_stdout.ToString(), Does.Contain("-i, --input-folder"));
        Assert.That(_stdout.ToString(), Does.Contain("-o, --output-folder"));
    }

    [TestCase("-i", "-o")]
    [TestCase("--input-folder", "--output-folder")]
    public void SuccessfulBuildReturnsZero(string inputFlag, string outputFlag)
    {
        _site.Write("scaffold/index.html", "hi\n");
        Assert.That(Run(inputFlag, _site.InputFolder, outputFlag, _site.OutputFolder), Is.Zero);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("hi\n"));
        Assert.That(_stdout.ToString(), Does.Contain("Construction complete"));
        Assert.That(_stderr.ToString(), Is.Empty);
    }

    [Test]
    public void LongOptionsAcceptAnEqualsSign()
    {
        _site.Write("scaffold/index.html", "hi\n");
        Assert.That(Run($"--input-folder={_site.InputFolder}", $"--output-folder={_site.OutputFolder}"), Is.Zero);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("hi\n"));
    }

    [Test]
    public void BuildErrorReturnsOneWithMessageOnStderr()
    {
        _site.Write("scaffold/index.html", "{{ missing }}\n");
        Assert.That(Run("-i", _site.InputFolder, "-o", _site.OutputFolder), Is.EqualTo(1));
        Assert.That(_stderr.ToString(), Does.Contain("Unknown variable 'missing'"));
    }

    [TestCase("")]
    [TestCase("-o out")]
    [TestCase("-i in")]
    [TestCase("-i in -o")]
    [TestCase("-i -o out")]
    [TestCase("-i in -o out --bogus")]
    [TestCase("-i in -o out extra")]
    [TestCase("-i in -o out --watch=yes")]
    [TestCase("-i in --watch")]
    public void BadArgumentsReturnTwoWithUsageOnStderr(string commandLine)
    {
        Assert.That(Run(commandLine.Split(' ', StringSplitOptions.RemoveEmptyEntries)), Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.StartWith("usage: scaffss"));
        Assert.That(_stdout.ToString(), Is.Empty);
    }

    [TestCase("-o out", "-i/--input-folder argument is required")]
    [TestCase("-i in", "-o/--output-folder argument is required")]
    [TestCase("-i in -o out --bogus", "unrecognized argument: --bogus")]
    public void BadArgumentMessageNamesTheCause(string commandLine, string cause)
    {
        Assert.That(Run(commandLine.Split(' ')), Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.Contain("error: "));
        Assert.That(_stderr.ToString(), Does.Contain(cause));
    }

    [TestCase("config.json", "[1, 2]", "must contain a JSON object")]
    [TestCase("config.json", "{not json", "is not valid JSON")]
    [TestCase("scaffold/index.html", "{{{ nope.html }}}\n", "Component 'nope.html' not found")]
    [TestCase("scaffold/index.html", "{{ missing }}\n", "index.html")]
    public void EveryBuildErrorReturnsOneAndNamesTheCause(string file, string content, string cause)
    {
        _site.Write(file, content);
        Assert.That(Run("-i", _site.InputFolder, "-o", _site.OutputFolder), Is.EqualTo(1));
        Assert.That(_stderr.ToString(), Does.Contain(cause));
        Assert.That(_stdout.ToString(), Does.Not.Contain("Construction complete"));
    }

    private int Run(params string[] args) => Cli.Run(args, _stdout, _stderr);
}
