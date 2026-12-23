namespace Scaffss.Tests;

[TestFixture]
public class CliTests : SiteTestBase
{
    private (int Code, string Out, string Err) Run(params string[] args)
    {
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var code = Cli.Run(args, stdout, stderr);
        return (code, stdout.ToString(), stderr.ToString());
    }

    [Test]
    public void MissingInputFolderReturnsOneWithMessage()
    {
        var missing = Path.Combine(Path.GetTempPath(), "scaffss-missing-" + Guid.NewGuid().ToString("N"));
        var (code, _, stderr) = Run("-i", missing, "-o", missing + "-out");
        Assert.That(code, Is.EqualTo(1));
        Assert.That(stderr, Does.Contain(missing));
        Assert.That(Directory.Exists(missing + "-out"), Is.False);
    }

    [TestCase("-h")]
    [TestCase("--help")]
    public void HelpListsAllOptionsAndReturnsZero(string flag)
    {
        var (code, stdout, stderr) = Run(flag);
        Assert.That(code, Is.EqualTo(0));
        Assert.That(stdout, Does.Contain("-i"));
        Assert.That(stdout, Does.Contain("--input-folder"));
        Assert.That(stdout, Does.Contain("-o"));
        Assert.That(stdout, Does.Contain("--output-folder"));
        Assert.That(stdout, Does.Contain("--watch"));
        Assert.That(stdout, Does.Contain("-h"));
        Assert.That(stdout, Does.Contain("--help"));
        Assert.That(stderr, Is.Empty);
    }

    [Test]
    public void SuccessfulBuildReturnsZero()
    {
        Site.Write("scaffold/index.html", "hi\n");
        var (code, stdout, _) = Run("-i", Site.Input, "-o", Site.Output);
        Assert.That(code, Is.EqualTo(0));
        Assert.That(stdout, Does.Contain("Construction complete"));
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("hi\n"));
    }

    [Test]
    public void LongOptionNamesWork()
    {
        Site.Write("scaffold/index.html", "hi\n");
        var (code, _, _) = Run("--input-folder", Site.Input, "--output-folder", Site.Output);
        Assert.That(code, Is.EqualTo(0));
    }

    [Test]
    public void MissingInputReturnsTwoWithUsage()
    {
        var (code, _, stderr) = Run("-o", Site.Output);
        Assert.That(code, Is.EqualTo(2));
        Assert.That(stderr, Does.Contain("usage"));
        Assert.That(stderr, Does.Contain("-i"));
    }

    [Test]
    public void MissingOutputReturnsTwoWithUsage()
    {
        var (code, _, stderr) = Run("-i", Site.Input);
        Assert.That(code, Is.EqualTo(2));
        Assert.That(stderr, Does.Contain("usage"));
        Assert.That(stderr, Does.Contain("-o"));
    }

    [Test]
    public void NoArgumentsReturnsTwo()
    {
        Assert.That(Run().Code, Is.EqualTo(2));
    }

    [Test]
    public void UnknownArgumentReturnsTwo()
    {
        var (code, _, stderr) = Run("-i", Site.Input, "-o", Site.Output, "--bogus");
        Assert.That(code, Is.EqualTo(2));
        Assert.That(stderr, Does.Contain("--bogus"));
    }

    [Test]
    public void OptionWithoutValueReturnsTwo()
    {
        Assert.That(Run("-i").Code, Is.EqualTo(2));
    }

    [Test]
    public void UnknownVariableReturnsOneAndNamesVariableAndFile()
    {
        Site.Write("scaffold/index.html", "{{ missing }}\n");
        var (code, _, stderr) = Run("-i", Site.Input, "-o", Site.Output);
        Assert.That(code, Is.EqualTo(1));
        Assert.That(stderr, Does.Contain("missing"));
        Assert.That(stderr, Does.Contain("index.html"));
    }

    [Test]
    public void NonObjectConfigReturnsOne()
    {
        Site.WriteConfig("[1]");
        var (code, _, stderr) = Run("-i", Site.Input, "-o", Site.Output);
        Assert.That(code, Is.EqualTo(1));
        Assert.That(stderr, Does.Contain("JSON object"));
    }

    [Test]
    public void MissingComponentReturnsOne()
    {
        Site.Write("scaffold/index.html", "{{{ gone.html }}}\n");
        var (code, _, stderr) = Run("-i", Site.Input, "-o", Site.Output);
        Assert.That(code, Is.EqualTo(1));
        Assert.That(stderr, Does.Contain("gone.html"));
    }
}
