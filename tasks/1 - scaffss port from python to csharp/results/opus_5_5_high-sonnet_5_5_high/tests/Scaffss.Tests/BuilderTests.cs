using System.Text;

namespace Scaffss.Tests;

public abstract class SiteTestBase
{
    protected TestSite Site = null!;

    [SetUp]
    public void SetUpSite() => Site = new TestSite();

    [TearDown]
    public void TearDownSite() => Site.Dispose();
}

[TestFixture]
public class ConfigLoadingBuilderTests : SiteTestBase
{
    [Test]
    public void NoConfigFileBuildsAndLeavesPagesUnchanged()
    {
        Site.Write("scaffold/index.html", "<p>hello</p>\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("<p>hello</p>\n"));
    }

    [Test]
    public void ValidObjectIsLoaded()
    {
        Site.WriteConfig("{\"version\": \"1.0.0\"}");
        Site.Write("scaffold/index.html", "<p>{{ version }}</p>\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("<p>1.0.0</p>\n"));
    }

    [TestCase("[1, 2]")]
    [TestCase("\"text\"")]
    [TestCase("42")]
    public void NonObjectConfigIsRejected(string json)
    {
        Site.WriteConfig(json);
        Site.Write("scaffold/index.html", "<p>hi</p>\n");
        var ex = Assert.Throws<BuildException>(() => Site.Build());
        Assert.That(ex!.Message, Does.Contain("must contain a JSON object"));
    }

    [Test]
    public void InvalidJsonFailsTheBuild()
    {
        Site.Write("config.json", "{not json");
        Site.Write("scaffold/index.html", "<p>hi</p>\n");
        Assert.Throws<BuildException>(() => Site.Build());
    }
}

[TestFixture]
public class SubstitutionBuilderTests : SiteTestBase
{
    [Test]
    public void VariableInHtmlPage()
    {
        Site.WriteConfig("{\"title\": \"Home\"}");
        Site.Write("scaffold/index.html", "<title>{{ title }}</title>\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("<title>Home</title>\n"));
    }

    [Test]
    public void VariableInCssPage()
    {
        Site.WriteConfig("{\"colour\": \"#fff\"}");
        Site.Write("scaffold/style.css", "body { color: {{ colour }}; }\n");
        Site.Build();
        Assert.That(Site.ReadOutput("style.css"), Is.EqualTo("body { color: #fff; }\n"));
    }

    [Test]
    public void WhitespaceInsideBracesIsOptional()
    {
        Site.WriteConfig("{\"v\": \"X\"}");
        Site.Write("scaffold/index.html", "{{v}}|{{ v }}|{{   v   }}\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("X|X|X\n"));
    }

    [Test]
    public void MultipleVariablesOnOneLine()
    {
        Site.WriteConfig("{\"a\": \"1\", \"b\": \"2\"}");
        Site.Write("scaffold/index.html", "{{ a }}-{{ b }}-{{ a }}\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("1-2-1\n"));
    }

    [Test]
    public void NonStringValuesUsePythonStr()
    {
        Site.WriteConfig("{\"n\": 1, \"f\": 1.5, \"t\": true, \"u\": false, \"z\": null}");
        Site.Write("scaffold/index.html", "{{ n }} {{ f }} {{ t }} {{ u }} {{ z }}\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("1 1.5 True False None\n"));
    }

    [Test]
    public void LargeIntegersAreRenderedInFull()
    {
        Site.WriteConfig("{\"big\": 12345678901234567890}");
        Site.Write("scaffold/index.html", "{{ big }}\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("12345678901234567890\n"));
    }

    [Test]
    public void VariablesInComponentAreReplacedAndIndentationKept()
    {
        Site.WriteConfig("{\"year\": \"2026\"}");
        Site.Write("components/footer.html", "<footer>\n  (c) {{ year }}\n</footer>\n");
        Site.Write("scaffold/index.html", "<body>\n    {{{ footer.html }}}\n</body>\n");
        Site.Build();
        Assert.That(
            Site.ReadOutput("index.html"),
            Is.EqualTo("<body>\n    <footer>\n      (c) 2026\n    </footer>\n</body>\n"));
    }

    [Test]
    public void VariablesInNestedScaffoldFolder()
    {
        Site.WriteConfig("{\"v\": \"ok\"}");
        Site.Write("scaffold/blog/post.html", "{{ v }}\n");
        Site.Build();
        Assert.That(Site.ReadOutput(Path.Combine("blog", "post.html")), Is.EqualTo("ok\n"));
    }
}

[TestFixture]
public class NonSubstitutionBuilderTests : SiteTestBase
{
    [Test]
    public void ComponentIncludeIsNotTreatedAsVariable()
    {
        Site.WriteConfig("{}");
        Site.Write("components/comp.html", "<p>component</p>\n");
        Site.Write("scaffold/index.html", "{{{ comp.html }}}\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("<p>component</p>\n"));
    }

    [Test]
    public void InvalidIdentifiersAreLeftAlone()
    {
        Site.WriteConfig("{}");
        const string content = "{{ 1abc }} {{ a-b }} {{ }}\n";
        Site.Write("scaffold/index.html", content);
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo(content));
    }

    [Test]
    public void ValuesAreNotExpandedRecursively()
    {
        Site.WriteConfig("{\"outer\": \"{{ inner }}\", \"inner\": \"nope\"}");
        Site.Write("scaffold/index.html", "{{ outer }}\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("{{ inner }}\n"));
    }

    [Test]
    public void OtherFileTypesAreCopiedVerbatim()
    {
        Site.WriteConfig("{\"version\": \"1.0.0\"}");
        Site.Write("scaffold/app.js", "const v = '{{ version }}';\n");
        Site.Build();
        Assert.That(Site.ReadOutput("app.js"), Is.EqualTo("const v = '{{ version }}';\n"));
    }

    [Test]
    public void BinaryFilesAreCopiedByteForByte()
    {
        byte[] bytes = [0, 255, 13, 10, 13, 200, 1];
        Site.WriteBytes("scaffold/img.bin", bytes);
        Site.Build();
        Assert.That(Site.ReadOutputBytes("img.bin"), Is.EqualTo(bytes));
    }
}

[TestFixture]
public class UnknownVariableBuilderTests : SiteTestBase
{
    [Test]
    public void UnknownVariableInPageNamesThePage()
    {
        Site.WriteConfig("{}");
        Site.Write("scaffold/index.html", "{{ missing }}\n");
        var ex = Assert.Throws<BuildException>(() => Site.Build());
        Assert.That(ex!.Message, Does.Contain("Unknown variable 'missing'"));
        Assert.That(ex.Message, Does.Contain(Path.Combine("scaffold", "index.html")));
    }

    [Test]
    public void UnknownVariableWithoutConfigFileFails()
    {
        Site.Write("scaffold/index.html", "{{ missing }}\n");
        var ex = Assert.Throws<BuildException>(() => Site.Build());
        Assert.That(ex!.Message, Does.Contain("Unknown variable 'missing'"));
    }

    [Test]
    public void UnknownVariableInComponentNamesTheComponent()
    {
        Site.WriteConfig("{}");
        Site.Write("components/footer.html", "{{ missing }}\n");
        Site.Write("scaffold/index.html", "{{{ footer.html }}}\n");
        var ex = Assert.Throws<BuildException>(() => Site.Build());
        Assert.That(ex!.Message, Does.Contain("Unknown variable 'missing'"));
        Assert.That(ex.Message, Does.Contain(Path.Combine("components", "footer.html")));
        Assert.That(ex.Message, Does.Not.Contain("index.html"));
    }
}

[TestFixture]
public class OutputAndStructureBuilderTests : SiteTestBase
{
    [Test]
    public void StaleOutputFilesAndFoldersAreWiped()
    {
        File.WriteAllText(Path.Combine(Site.Output, "stale.html"), "old");
        Directory.CreateDirectory(Path.Combine(Site.Output, "old", "deep"));
        File.WriteAllText(Path.Combine(Site.Output, "old", "deep", "x.txt"), "old");
        Site.Write("scaffold/index.html", "new\n");
        Site.Build();
        Assert.That(Site.OutputExists("stale.html"), Is.False);
        Assert.That(Site.OutputExists("old"), Is.False);
        Assert.That(Directory.Exists(Site.Output), Is.True);
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("new\n"));
    }

    [Test]
    public void MissingOutputFolderIsCreated()
    {
        Directory.Delete(Site.Output);
        Site.Write("scaffold/index.html", "x\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("x\n"));
    }

    [Test]
    public void EmptyDirectoriesAreMirrored()
    {
        Directory.CreateDirectory(Path.Combine(Site.Input, "scaffold", "a", "b"));
        Site.Build();
        Assert.That(Directory.Exists(Path.Combine(Site.Output, "a", "b")), Is.True);
    }

    [Test]
    public void LogListsFilesAndCompletion()
    {
        Site.Write("scaffold/index.html", "x\n");
        var log = Site.Build();
        Assert.That(log, Does.Contain("Constructing [1] index.html"));
        Assert.That(log.TrimEnd(), Does.EndWith("Construction complete"));
    }

    [Test]
    public void CrLfAndLoneCrAreNormalisedToLf()
    {
        Site.Write("scaffold/index.html", "a\r\nb\rc\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("a\nb\nc\n"));
    }

    [Test]
    public void BomIsPreservedAndNotAdded()
    {
        Site.WriteBytes("scaffold/with.html", [0xEF, 0xBB, 0xBF, (byte)'a', (byte)'\n']);
        Site.Write("scaffold/without.html", "b\n");
        Site.Build();
        Assert.That(Site.ReadOutputBytes("with.html"), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a', (byte)'\n' }));
        Assert.That(Site.ReadOutputBytes("without.html"), Is.EqualTo(new byte[] { (byte)'b', (byte)'\n' }));
    }

    [Test]
    public void ComponentWithoutTrailingNewlineIsJoinedAsIs()
    {
        Site.Write("components/c.html", "one\ntwo");
        Site.Write("scaffold/index.html", "  {{{ c.html }}}\nafter\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("  one\n  twoafter\n"));
    }

    [Test]
    public void MissingComponentFailsNamingComponentAndPage()
    {
        Site.Write("scaffold/index.html", "{{{ nope.html }}}\n");
        var ex = Assert.Throws<BuildException>(() => Site.Build());
        Assert.That(ex!.Message, Does.Contain("nope.html"));
        Assert.That(ex.Message, Does.Contain("index.html"));
    }

    [Test]
    public void ComponentsAreNotExpandedRecursively()
    {
        Site.Write("components/outer.html", "{{{ inner.html }}}\n");
        Site.Write("components/inner.html", "inner\n");
        Site.Write("scaffold/index.html", "{{{ outer.html }}}\n");
        Site.Build();
        Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("{{{ inner.html }}}\n"));
    }
}
