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
        _stdout.Dispose();
        _stderr.Dispose();
        _site.Dispose();
    }

    private int Run(params string[] args) => Cli.Run(args, _stdout, _stderr);

    [TestCase("-h")]
    [TestCase("--help")]
    public void HelpListsEveryOptionAndSucceeds(string argument)
    {
        Assert.That(Run(argument), Is.EqualTo(0));
        foreach (var option in new[] { "-i", "--input-folder", "-o", "--output-folder", "--watch", "-h", "--help" })
        {
            // As a whole word: "--input-folder" must not count as "-i".
            Assert.That(_stdout.ToString(), Does.Match($@"(?<![\w-]){option}(?![\w-])"));
        }

        Assert.That(_stderr.ToString(), Is.Empty);
    }

    [TestCase("-i", "-o")]
    [TestCase("--input-folder", "--output-folder")]
    public void SuccessfulBuildReturnsZero(string inputFlag, string outputFlag)
    {
        _site.Write("scaffold/index.html", "hello\n");
        Assert.That(Run(inputFlag, _site.InputFolder, outputFlag, _site.OutputFolder), Is.EqualTo(0));
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("hello\n"));
        Assert.That(_stdout.ToString(), Does.Contain("Construction complete"));
        Assert.That(_stderr.ToString(), Is.Empty);
    }

    [Test]
    public void BuildErrorReturnsOneWithTheMessageOnStderr()
    {
        _site.Write("scaffold/index.html", "{{ missing }}\n");
        Assert.That(Run("-i", _site.InputFolder, "-o", _site.OutputFolder), Is.EqualTo(1));
        Assert.That(_stderr.ToString(), Does.Contain("Unknown variable 'missing'"));
    }

    [TestCase(null, null, "{{ missing }}\n", new[] { "'missing'", "index.html" })]
    [TestCase(null, "{{ missing }}\n", "{{{ part.html }}}\n", new[] { "'missing'", "part.html" })]
    [TestCase("[1, 2]", null, "hi\n", new[] { "config.json", "JSON object" })]
    [TestCase("{not json", null, "hi\n", new[] { "config.json", "not valid JSON" })]
    [TestCase(null, null, "{{{ nowhere.html }}}\n", new[] { "nowhere.html" })]
    public void EveryBuildErrorReturnsOneAndNamesTheCause(string? config, string? component, string page, string[] named)
    {
        if (config is not null)
        {
            _site.WriteConfig(config);
        }

        if (component is not null)
        {
            _site.Write("components/part.html", component);
        }

        _site.Write("scaffold/index.html", page);
        Assert.That(Run("-i", _site.InputFolder, "-o", _site.OutputFolder), Is.EqualTo(1));
        foreach (var name in named)
        {
            Assert.That(_stderr.ToString(), Does.Contain(name));
        }

        Assert.That(_stdout.ToString(), Does.Not.Contain("Construction complete"));
    }

    [TestCase(new string[0], "-i")]
    [TestCase(new[] { "-o", "out" }, "-i")]
    [TestCase(new[] { "-i", "in" }, "-o")]
    [TestCase(new[] { "-i", "in", "-o" }, "-o")]
    [TestCase(new[] { "-i", "-o", "out" }, "-i")]
    [TestCase(new[] { "-i", "in", "-o", "" }, "-o")]
    [TestCase(new[] { "--bogus" }, "--bogus")]
    [TestCase(new[] { "-i", "in", "-o", "out", "extra" }, "extra")]
    public void BadArgumentsReturnTwoWithUsageOnStderr(string[] args, string named)
    {
        Assert.That(Run(args), Is.EqualTo(2));
        Assert.That(_stderr.ToString(), Does.StartWith("usage:"));
        Assert.That(_stderr.ToString().Split('\n')[1], Does.Contain(named));
        Assert.That(_stdout.ToString(), Is.Empty);
    }
}
