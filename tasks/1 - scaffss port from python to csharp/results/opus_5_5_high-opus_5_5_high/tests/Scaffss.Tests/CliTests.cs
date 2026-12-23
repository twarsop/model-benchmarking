namespace Scaffss.Tests;

public class CliTests
{
    private TestSite _site;

    [SetUp]
    public void SetUp() => _site = new TestSite();

    [TearDown]
    public void TearDown() => _site.Dispose();

    [TestCase("--help")]
    [TestCase("-h")]
    public void HelpListsEveryOption(string flag)
    {
        var (exitCode, stdout, stderr) = Run(flag);

        Assert.That(exitCode, Is.Zero);
        Assert.That(stderr, Is.Empty);
        foreach (var option in new[] { "-i", "--input-folder", "-o", "--output-folder", "--watch", "-h", "--help" })
        {
            Assert.That(stdout, Does.Match($@"(?m)^  (.*, )?{option}\b"), option);
        }
    }

    [TestCase("-i", "-o")]
    [TestCase("--input-folder", "--output-folder")]
    public void SuccessfulBuildReturnsZero(string inputFlag, string outputFlag)
    {
        _site.Write("scaffold/index.html", "<p>hi</p>\n");

        var (exitCode, stdout, stderr) = Run(outputFlag, _site.OutputFolder, inputFlag, _site.InputFolder);

        Assert.That(exitCode, Is.Zero);
        Assert.That(stdout, Does.Contain("Constructing [1] index.html").And.Contain("Construction complete"));
        Assert.That(stderr, Is.Empty);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>hi</p>\n"));
    }

    [Test]
    public void LongOptionsAcceptAnEqualsSign()
    {
        _site.Write("scaffold/index.html", "<p>hi</p>\n");

        var (exitCode, _, _) = Run($"--input-folder={_site.InputFolder}", $"--output-folder={_site.OutputFolder}");

        Assert.That(exitCode, Is.Zero);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>hi</p>\n"));
    }

    [Test]
    public void BuildErrorReturnsOneWithTheMessage()
    {
        _site.Write("scaffold/index.html", "{{ missing }}\n");

        var (exitCode, stdout, stderr) = Run("-i", _site.InputFolder, "-o", _site.OutputFolder);

        Assert.That(exitCode, Is.EqualTo(1));
        Assert.That(stderr, Does.Contain("Unknown variable 'missing'").And.Contain("index.html"));
        Assert.That(stdout, Does.Not.Contain("Construction complete"));
    }

    [TestCase("config.json", "[1, 2]", "must contain a JSON object")]
    [TestCase("config.json", "{not json", "config.json")]
    [TestCase("scaffold/index.html", "{{{ nowhere.html }}}\n", "nowhere.html")]
    [TestCase("components/footer.html", "{{ missing }}\n", "footer.html")]
    public void EveryBuildErrorReturnsOneNamingTheCause(string file, string content, string cause)
    {
        _site.Write("components/footer.html", "<p>footer</p>\n");
        _site.Write("scaffold/index.html", "{{{ footer.html }}}\n");
        _site.Write(file, content);

        var (exitCode, stdout, stderr) = Run("-i", _site.InputFolder, "-o", _site.OutputFolder);

        Assert.That(exitCode, Is.EqualTo(1));
        Assert.That(stderr, Does.Contain(cause));
        Assert.That(stdout, Does.Not.Contain("Construction complete"));
    }

    [Test]
    public void MissingInputFolderIsAUsageError() =>
        AssertUsageError("missing required argument -i/--input-folder", "-o", _site.OutputFolder);

    [Test]
    public void MissingOutputFolderIsAUsageError() =>
        AssertUsageError("missing required argument -o/--output-folder", "-i", _site.InputFolder);

    [Test]
    public void OptionWithoutAValueIsAUsageError()
    {
        AssertUsageError("-i needs a folder", "-o", _site.OutputFolder, "-i");
        AssertUsageError("-i needs a folder", "-i", "-o", _site.OutputFolder);
        AssertUsageError("--output-folder needs a folder", "-i", _site.InputFolder, "--output-folder=");
    }

    [TestCase("--bogus")]
    [TestCase("stray")]
    [TestCase("--watch=yes")]
    public void UnknownArgumentIsAUsageError(string argument) =>
        AssertUsageError($"unknown argument '{argument}'", "-i", _site.InputFolder, "-o", _site.OutputFolder, argument);

    private static void AssertUsageError(string cause, params string[] args)
    {
        var (exitCode, stdout, stderr) = Run(args);

        Assert.That(exitCode, Is.EqualTo(2));
        Assert.That(stderr, Does.Contain("usage: scaffss").And.Contain(cause));
        Assert.That(stdout, Is.Empty);
    }

    private static (int ExitCode, string Stdout, string Stderr) Run(params string[] args)
    {
        using var stdout = new StringWriter();
        using var stderr = new StringWriter();
        var exitCode = Cli.Run(args, stdout, stderr);
        return (exitCode, stdout.ToString(), stderr.ToString());
    }
}
