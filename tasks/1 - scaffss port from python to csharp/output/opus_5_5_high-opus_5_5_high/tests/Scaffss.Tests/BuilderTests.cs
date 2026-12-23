using System.Text;

namespace Scaffss.Tests;

public class BuilderTests
{
    private TestSite _site;

    [SetUp]
    public void SetUp() => _site = new TestSite();

    [TearDown]
    public void TearDown() => _site.Dispose();

    // Output folder

    [Test]
    public void StaleOutputIsDeleted()
    {
        _site.WriteOutput("stale.html", "old");
        _site.WriteOutput(".stale", "old");
        _site.WriteOutput("stale/nested/old.html", "old");
        _site.Write("scaffold/index.html", "new\n");

        Build();

        Assert.That(OutputEntries(), Is.EqualTo(new[] { "index.html" }));
    }

    [Test]
    public void OutputFolderIsKeptWhenThereIsNothingToBuild()
    {
        _site.WriteOutput("stale.html", "old");

        Build();

        Assert.That(_site.OutputFolder, Does.Exist);
        Assert.That(OutputEntries(), Is.Empty);
    }

    [Test]
    public void MissingOutputFolderIsCreated()
    {
        Directory.Delete(_site.OutputFolder);
        _site.Write("scaffold/index.html", "<p>hi</p>\n");

        Build();

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>hi</p>\n"));
    }

    [Test]
    public void EmptyScaffoldFoldersAreMirrored()
    {
        Directory.CreateDirectory(_site.InputPath("scaffold/a/empty"));

        Build();

        Assert.That(_site.OutputPath("a/empty"), Does.Exist);
    }

    [Test]
    public void OutputPathThatIsAFileFails()
    {
        Directory.Delete(_site.OutputFolder);
        File.WriteAllText(_site.OutputFolder, "a file");

        BuildFails();
    }

    [Test]
    public void EachFileIsLogged()
    {
        _site.Write("scaffold/index.html", "");
        _site.Write("scaffold/blog/post.html", "");

        var log = Build();

        Assert.That(
            log.Split(Environment.NewLine),
            Is.EqualTo(new[]
            {
                "Constructing [1] index.html",
                $"Constructing [2] {Path.Combine("blog", "post.html")}",
                "Construction complete",
                "",
            }));
    }

    // Config loading

    [Test]
    public void NoConfigFileLeavesPagesUnchanged() => AssertPage("<p>hello</p>\n", "<p>hello</p>\n");

    [Test]
    public void ValidObjectIsLoaded()
    {
        _site.WriteConfig(new { version = "1.0.0" });
        AssertPage("<p>{{ version }}</p>\n", "<p>1.0.0</p>\n");
    }

    [TestCase("[1, 2]")]
    [TestCase("\"text\"")]
    [TestCase("42")]
    [TestCase("null")]
    public void NonObjectConfigIsRejected(string config)
    {
        _site.Write("config.json", config);
        _site.Write("scaffold/index.html", "<p>hi</p>\n");

        var message = BuildFails();

        Assert.That(message, Does.Contain("must contain a JSON object"));
        Assert.That(message, Does.Contain(_site.InputPath("config.json")));
    }

    [TestCase("{not json")]
    [TestCase("")]
    [TestCase("""{"v": "\ud800"}""")]
    public void InvalidJsonFails(string config)
    {
        _site.Write("config.json", config);
        _site.Write("scaffold/index.html", "<p>hi</p>\n");

        Assert.That(BuildFails(), Does.Contain(_site.InputPath("config.json")));
    }

    [Test]
    public void BadConfigLeavesTheLastBuildInPlace()
    {
        _site.Write("config.json", "{not json");
        _site.WriteOutput("index.html", "last build");

        BuildFails();

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("last build"));
    }

    // Substitution

    [Test]
    public void VariableInHtmlPage()
    {
        _site.WriteConfig(new { title = "Home" });
        AssertPage("<title>{{ title }}</title>\n", "<title>Home</title>\n");
    }

    [Test]
    public void VariableInCssPage()
    {
        _site.WriteConfig(new { colour = "#fff" });
        _site.Write("scaffold/style.css", "body { color: {{ colour }}; }\n");

        Build();

        Assert.That(_site.ReadOutput("style.css"), Is.EqualTo("body { color: #fff; }\n"));
    }

    [Test]
    public void WhitespaceInsideBracesIsOptional()
    {
        _site.WriteConfig(new { v = "X" });
        AssertPage("{{v}}|{{ v }}|{{   v   }}|{{\tv }}\n", "X|X|X|X\n");
    }

    [Test]
    public void MultipleVariablesOnOneLine()
    {
        _site.WriteConfig(new { a = "1", b = "2" });
        AssertPage("{{ a }}-{{ b }}-{{ a }}\n", "1-2-1\n");
    }

    [TestCase("true", "True")]
    [TestCase("false", "False")]
    [TestCase("null", "None")]
    [TestCase("42", "42")]
    [TestCase("-7", "-7")]
    [TestCase("12345678901234567890", "12345678901234567890")]
    [TestCase("1.5", "1.5")]
    [TestCase("\"caf\\u00e9 $1 $&\"", "caf\u00e9 $1 $&")]
    public void ValuesRenderLikePythonStr(string json, string expected)
    {
        _site.Write("config.json", $$"""{"v": {{json}}}""");
        AssertPage("{{ v }}\n", expected + "\n");
    }

    [Test]
    public void LastDuplicateNameWins()
    {
        _site.Write("config.json", """{"v": "first", "v": "last"}""");
        AssertPage("{{ v }}\n", "last\n");
    }

    [Test]
    public void VariablesInComponentAreReplacedAndIndentationKept()
    {
        _site.WriteConfig(new { year = "2026" });
        _site.Write("components/footer.html", "<footer>\n  (c) {{ year }}\n</footer>\n");
        AssertPage(
            "<body>\n    {{{ footer.html }}}\n</body>\n",
            "<body>\n    <footer>\n      (c) 2026\n    </footer>\n</body>\n");
    }

    [Test]
    public void VariablesInNestedScaffoldFolder()
    {
        _site.WriteConfig(new { v = "ok" });
        _site.Write("scaffold/blog/2026/post.html", "{{ v }}\n");

        Build();

        Assert.That(_site.ReadOutput("blog/2026/post.html"), Is.EqualTo("ok\n"));
    }

    // Non-substitution

    [Test]
    public void ComponentIncludeIsNotTreatedAsVariable()
    {
        _site.WriteConfig(new { comp = "variable" });
        _site.Write("components/comp", "<p>component</p>\n");
        AssertPage("{{{ comp }}}\n", "<p>component</p>\n");
    }

    [Test]
    public void ThreeBracesWithoutAnIncludeAreLeftAlone()
    {
        _site.WriteConfig(new { v = "X" });
        AssertPage("{{{ v }}\n{{ v }}}\n", "{{{ v }}\n{{ v }}}\n");
    }

    [Test]
    public void InvalidIdentifiersAreLeftAlone()
    {
        _site.WriteConfig(new { });
        AssertPage("{{ 1abc }} {{ a-b }} {{ }}\n", "{{ 1abc }} {{ a-b }} {{ }}\n");
    }

    [Test]
    public void ValuesAreNotExpandedRecursively()
    {
        _site.WriteConfig(new { outer = "{{ inner }}", inner = "nope" });
        AssertPage("{{ outer }}\n", "{{ inner }}\n");
    }

    [Test]
    public void ComponentsAreNotExpandedRecursively()
    {
        _site.Write("components/outer.html", "{{{ inner.html }}}\n");
        _site.Write("components/inner.html", "nope\n");
        AssertPage("{{{ outer.html }}}\n", "{{{ inner.html }}}\n");
    }

    [TestCase("app.js")]
    [TestCase("page.HTML")]
    [TestCase(".html")]
    public void OtherFileTypesAreCopiedVerbatim(string file)
    {
        _site.WriteConfig(new { version = "1.0.0" });
        byte[] content = [.. "{{ version }}\r\n{{{ missing.html }}}\r"u8, 0xFF, 0x00];
        _site.WriteBytes($"scaffold/{file}", content);

        Build();

        Assert.That(_site.ReadOutputBytes(file), Is.EqualTo(content));
    }

    // Text handling

    [Test]
    public void NewlinesAreNormalised()
    {
        _site.Write("components/comp.html", "x\r\ny\rz");
        AssertPage("a\r\nb\rc\n\n {{{ comp.html }}}\r\nd", "a\nb\nc\n\n x\n y\n zd");
    }

    [Test]
    public void ByteOrderMarkIsKept()
    {
        _site.WriteBytes("scaffold/index.html", [0xEF, 0xBB, 0xBF, .. "<p>\u00e9</p>\n"u8]);

        Build();

        Assert.That(
            _site.ReadOutputBytes("index.html"),
            Is.EqualTo((byte[])[0xEF, 0xBB, 0xBF, .. "<p>\u00e9</p>\n"u8]));
    }

    [Test]
    public void IndentationCountsCodePoints()
    {
        // The host text is part of the component's name, so the file has to be named after it.
        _site.Write("components/\U0001F600 comp.html", "x\n");
        AssertPage("\U0001F600 {{{comp.html}}}\n", "  x\n");
    }

    [Test]
    public void InvalidUtf8NamesTheFile()
    {
        _site.WriteBytes("scaffold/index.html", [0xFF, 0xFE]);

        Assert.That(BuildFails(), Does.Contain(_site.InputPath("scaffold/index.html")));
    }

    // Unknown variables and missing components

    [Test]
    public void UnknownVariableInPageNamesThePage()
    {
        _site.WriteConfig(new { });
        _site.Write("scaffold/index.html", "{{ missing }}\n");

        var message = BuildFails();

        Assert.That(message, Does.Contain("Unknown variable 'missing'"));
        Assert.That(message, Does.Contain(Path.Combine("scaffold", "index.html")));
    }

    [Test]
    public void UnknownVariableWithoutConfigFileFails()
    {
        _site.Write("scaffold/index.html", "{{ missing }}\n");

        Assert.That(BuildFails(), Does.Contain("Unknown variable 'missing'"));
    }

    [Test]
    public void UnknownVariableInComponentNamesTheComponent()
    {
        _site.WriteConfig(new { });
        _site.Write("components/footer.html", "{{ missing }}\n");
        _site.Write("scaffold/index.html", "{{{ footer.html }}}\n");

        var message = BuildFails();

        Assert.That(message, Does.Contain("Unknown variable 'missing'"));
        Assert.That(message, Does.Contain(Path.Combine("components", "footer.html")));
        Assert.That(message, Does.Not.Contain("index.html"));
    }

    [Test]
    public void MissingComponentNamesTheComponentAndPage()
    {
        _site.Write("scaffold/index.html", "{{{ nowhere.html }}}\n");

        var message = BuildFails();

        Assert.That(message, Does.Contain("'nowhere.html'"));
        Assert.That(message, Does.Contain(Path.Combine("scaffold", "index.html")));
    }

    private string Build()
    {
        using var log = new StringWriter();
        SiteBuilder.Build(_site.InputFolder, _site.OutputFolder, log);
        return log.ToString();
    }

    private string BuildFails() => Assert.Throws<BuildException>(() => Build())!.Message;

    private void AssertPage(string page, string expected)
    {
        _site.Write("scaffold/index.html", page);
        Build();
        // Bytes, so that a BOM or a changed newline can't go unnoticed.
        Assert.That(Encoding.UTF8.GetString(_site.ReadOutputBytes("index.html")), Is.EqualTo(expected));
    }

    private IEnumerable<string> OutputEntries() =>
        Directory.GetFileSystemEntries(_site.OutputFolder, "*", SearchOption.AllDirectories)
            .Select(entry => Path.GetRelativePath(_site.OutputFolder, entry));
}
