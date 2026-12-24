namespace Scaffss.Tests;

public class BuilderTests
{
    private TestSite _site = null!;

    [SetUp]
    public void SetUp() => _site = new TestSite();

    [TearDown]
    public void TearDown() => _site.Dispose();

    // Ported from tests/test_config.py: config loading.

    [Test]
    public void NoConfigFileBuildsAndLeavesPagesUnchanged()
    {
        _site.Write("scaffold/index.html", "<p>hello</p>\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>hello</p>\n"));
    }

    [Test]
    public void ValidObjectIsLoaded()
    {
        _site.WriteConfig(new { version = "1.0.0" });
        _site.Write("scaffold/index.html", "<p>{{ version }}</p>\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>1.0.0</p>\n"));
    }

    [TestCase("[1, 2]")]
    [TestCase("\"text\"")]
    [TestCase("42")]
    [TestCase("null")]
    public void NonObjectConfigIsRejected(string config)
    {
        _site.Write("config.json", config);
        _site.Write("scaffold/index.html", "<p>hi</p>\n");
        Assert.That(BuildError(), Does.Contain("must contain a JSON object"));
    }

    [TestCase("{not json")]
    [TestCase("")]
    [TestCase("{\"a\": 1,}")]
    [TestCase("\uFEFF{}")]
    public void InvalidJsonFailsTheBuild(string config)
    {
        _site.Write("config.json", config);
        _site.Write("scaffold/index.html", "<p>hi</p>\n");
        Assert.That(BuildError(), Does.Contain("config.json"));
    }

    [Test]
    public void BadConfigLeavesTheOutputAlone()
    {
        _site.Write("config.json", "[]");
        _site.WriteOutput("previous.html", "previous");
        BuildError();
        Assert.That(_site.OutputPath("previous.html"), Does.Exist);
    }

    // Ported: substitution.

    [Test]
    public void VariableInHtmlPage()
    {
        _site.WriteConfig(new { title = "Home" });
        _site.Write("scaffold/index.html", "<title>{{ title }}</title>\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<title>Home</title>\n"));
    }

    [Test]
    public void VariableInCssPage()
    {
        _site.WriteConfig(new { colour = "#fff" });
        _site.Write("scaffold/style.css", "body { color: {{ colour }}; }\n");
        _site.Build();
        Assert.That(_site.ReadOutput("style.css"), Is.EqualTo("body { color: #fff; }\n"));
    }

    [Test]
    public void WhitespaceInsideBracesIsOptional()
    {
        _site.WriteConfig(new { v = "X" });
        _site.Write("scaffold/index.html", "{{v}}|{{ v }}|{{   v   }}|{{\t\u00A0\u001Cv\u001F }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("X|X|X|X\n"));
    }

    [Test]
    public void MultipleVariablesOnOneLine()
    {
        _site.WriteConfig(new { a = "1", b = "2" });
        _site.Write("scaffold/index.html", "{{ a }}-{{ b }}-{{ a }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("1-2-1\n"));
    }

    [Test]
    public void NonStringValuesUsePythonStr()
    {
        _site.Write("config.json", "{\"n\": 1, \"f\": 1.5, \"t\": true, \"z\": null}");
        _site.Write("scaffold/index.html", "{{ n }} {{ f }} {{ t }} {{ z }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("1 1.5 True None\n"));
    }

    [TestCase("true", "True")]
    [TestCase("false", "False")]
    [TestCase("null", "None")]
    [TestCase("42", "42")]
    [TestCase("-0", "0")]
    [TestCase("12345678901234567890", "12345678901234567890")]
    [TestCase("2.0", "2.0")]
    [TestCase("\"$1 \\u00e9\"", "$1 \u00e9")]
    public void ValueRendersAsPythonWould(string json, string expected)
    {
        _site.Write("config.json", $"{{\"v\": {json}}}");
        _site.Write("scaffold/index.html", "{{ v }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo(expected + "\n"));
    }

    [Test]
    public void LastDuplicateConfigKeyWins()
    {
        _site.Write("config.json", "{\"v\": \"first\", \"v\": \"last\"}");
        _site.Write("scaffold/index.html", "{{ v }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("last\n"));
    }

    [Test]
    public void VariablesInComponentAreReplacedAndIndentationKept()
    {
        _site.WriteConfig(new { year = "2026" });
        _site.Write("components/footer.html", "<footer>\n  (c) {{ year }}\n</footer>\n");
        _site.Write("scaffold/index.html", "<body>\n    {{{ footer.html }}}\n</body>\n");
        _site.Build();
        Assert.That(
            _site.ReadOutput("index.html"),
            Is.EqualTo("<body>\n    <footer>\n      (c) 2026\n    </footer>\n</body>\n"));
    }

    [Test]
    public void IndentationIsTheColumnOfTheFirstBraceInCodePoints()
    {
        // Text around the braces is part of the name. The emoji is one column, though two UTF-16 code units.
        _site.Write("components/\U0001F600 c.html", "x\n");
        _site.Write("scaffold/index.html", "\U0001F600{{{ c.html }}}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo(" x\n"));
    }

    [Test]
    public void ComponentWithoutTrailingNewlineJoinsTheNextLine()
    {
        _site.Write("components/c.html", "<a>");
        _site.Write("scaffold/index.html", "{{{ c.html }}}\n<b>");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<a><b>"));
    }

    [Test]
    public void VariablesInNestedScaffoldFolder()
    {
        _site.WriteConfig(new { v = "ok" });
        _site.Write("scaffold/blog/post.html", "{{ v }}\n");
        var log = _site.Build();
        Assert.That(_site.ReadOutput("blog/post.html"), Is.EqualTo("ok\n"));
        Assert.That(log, Does.Contain($"Constructing [1] {Path.Combine("blog", "post.html")}"));
        Assert.That(log, Does.Contain("Construction complete"));
    }

    [Test]
    public void EmptyScaffoldDirectoriesAreMirrored()
    {
        Directory.CreateDirectory(_site.InputPath("scaffold/a/b"));
        _site.Build();
        Assert.That(_site.OutputPath("a/b"), Does.Exist);
    }

    // Ported: non-substitution.

    [Test]
    public void ComponentIncludeIsNotTreatedAsVariable()
    {
        _site.WriteConfig(new { });
        _site.Write("components/comp.html", "<p>component</p>\n");
        _site.Write("scaffold/index.html", "{{{ comp.html }}}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>component</p>\n"));
    }

    [Test]
    public void TripleBracesAreNeverTreatedAsAVariable()
    {
        // "x" is both a variable and a component name; only the component may be used.
        _site.WriteConfig(new { x = "variable" });
        _site.Write("components/x", "component\n");
        _site.Write("scaffold/index.html", "{{{ x }}}\n{{{ x\nx }}}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("component\n{{{ x\nx }}}\n"));
    }

    [Test]
    public void InvalidIdentifiersAreLeftAlone()
    {
        const string content = "{{ 1abc }} {{ a-b }} {{ }}\n";
        _site.WriteConfig(new { });
        _site.Write("scaffold/index.html", content);
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo(content));
    }

    [Test]
    public void ValuesAreNotExpandedRecursively()
    {
        _site.WriteConfig(new { outer = "{{ inner }}", inner = "nope" });
        _site.Write("scaffold/index.html", "{{ outer }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("{{ inner }}\n"));
    }

    [Test]
    public void ComponentsAreNotExpandedRecursively()
    {
        _site.Write("components/outer.html", "{{{ inner.html }}}\n");
        _site.Write("components/inner.html", "nope\n");
        _site.Write("scaffold/index.html", "{{{ outer.html }}}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("{{{ inner.html }}}\n"));
    }

    [TestCase("app.js")]
    [TestCase("INDEX.HTML")]
    [TestCase(".html")]
    public void OtherFileTypesAreCopiedVerbatim(string fileName)
    {
        byte[] content = [0xEF, 0xBB, 0xBF, 0x00, 0xFF, (byte)'\r', (byte)'\n', .. "{{ version }}"u8];
        _site.WriteConfig(new { version = "1.0.0" });
        _site.WriteBytes($"scaffold/{fileName}", content);
        _site.Build();
        Assert.That(_site.ReadOutputBytes(fileName), Is.EqualTo(content));
    }

    // Encoding and newlines.

    [Test]
    public void BomIsKeptAndNotAdded()
    {
        _site.Write("scaffold/bom.html", "\uFEFFa\n");
        _site.Write("scaffold/plain.html", "a\n");
        _site.Build();
        Assert.That(_site.ReadOutputBytes("bom.html"), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'a', (byte)'\n' }));
        Assert.That(_site.ReadOutputBytes("plain.html"), Is.EqualTo("a\n"u8.ToArray()));
    }

    [Test]
    public void CrlfAndCrAreNormalisedToLf()
    {
        _site.Write("components/c.html", "c\r\nd\r");
        _site.Write("scaffold/index.html", "a\r\nb\r  {{{ c.html }}}\r\n\r\r\ne");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("a\nb\n  c\n  d\n\n\ne"));
    }

    [Test]
    public void InvalidUtf8FailsTheBuild()
    {
        _site.WriteBytes("scaffold/index.html", [0xFF]);
        Assert.That(BuildError(), Does.Contain("index.html"));
    }

    // Output wiping.

    [Test]
    public void StaleFilesAndFoldersAreRemovedFromOutput()
    {
        _site.WriteOutput("stale.html", "old");
        _site.WriteOutput(".hidden", "old");
        _site.WriteOutput("stale/nested/file.txt", "old");
        _site.Write("scaffold/index.html", "new\n");
        _site.Build();
        Assert.That(
            Directory.GetFileSystemEntries(_site.OutputFolder),
            Is.EqualTo(new[] { _site.OutputPath("index.html") }));
    }

    [Test]
    public void MissingOutputFolderIsCreated()
    {
        Directory.Delete(_site.OutputFolder);
        _site.Write("scaffold/index.html", "new\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("new\n"));
    }

    [Test]
    public void OutputFolderItselfIsKept()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Uses Unix file modes to tell a kept folder from a recreated one.");
            return;
        }

        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        File.SetUnixFileMode(_site.OutputFolder, mode);
        _site.WriteOutput("stale.html", "old");

        _site.Build();

        Assert.That(File.GetUnixFileMode(_site.OutputFolder), Is.EqualTo(mode));
        Assert.That(_site.OutputPath("stale.html"), Does.Not.Exist);
    }

    [Test]
    public void LinksInOutputAreRemovedWithoutFollowingThem()
    {
        var outside = Path.Combine(_site.Root, "outside");
        Directory.CreateDirectory(outside);
        var keep = Path.Combine(outside, "keep.txt");
        File.WriteAllText(keep, "keep");
        Directory.CreateSymbolicLink(_site.OutputPath("folder-link"), outside);
        File.CreateSymbolicLink(_site.OutputPath("file-link"), keep);

        _site.Build();

        Assert.That(Directory.GetFileSystemEntries(_site.OutputFolder), Is.Empty);
        Assert.That(keep, Does.Exist);
    }

    // Errors.

    [Test]
    public void UnknownVariableInPageNamesThePage()
    {
        _site.WriteConfig(new { });
        _site.Write("scaffold/index.html", "{{ missing }}\n");
        var error = BuildError();
        Assert.That(error, Does.Contain("Unknown variable 'missing'"));
        Assert.That(error, Does.Contain(Path.Combine("scaffold", "index.html")));
    }

    [Test]
    public void UnknownVariableWithoutConfigFileFails()
    {
        _site.Write("scaffold/index.html", "{{ missing }}\n");
        Assert.That(BuildError(), Does.Contain("Unknown variable 'missing'"));
    }

    [Test]
    public void UnknownVariableInComponentNamesTheComponent()
    {
        _site.WriteConfig(new { });
        _site.Write("components/footer.html", "{{ missing }}\n");
        _site.Write("scaffold/index.html", "{{{ footer.html }}}\n");
        var error = BuildError();
        Assert.That(error, Does.Contain("Unknown variable 'missing'"));
        Assert.That(error, Does.Contain(Path.Combine("components", "footer.html")));
        Assert.That(error, Does.Not.Contain("index.html"));
    }

    [TestCase("nope.html")]
    [TestCase("")]
    public void MissingComponentNamesTheComponentAndPage(string name)
    {
        _site.Write("scaffold/index.html", $"{{{{{{ {name} }}}}}}\n");
        var error = BuildError();
        Assert.That(error, Does.Contain($"Component '{name}'"));
        Assert.That(error, Does.Contain("index.html"));
    }

    [Test]
    public void EmptyOutputFolderIsRejected() =>
        Assert.Throws<BuildException>(() => SiteBuilder.Build(_site.InputFolder, "", TextWriter.Null));

    [Test]
    public void OutputThatIsAFileIsRejected()
    {
        var file = Path.Combine(_site.Root, "file");
        File.WriteAllText(file, "");
        Assert.Throws<BuildException>(() => SiteBuilder.Build(_site.InputFolder, file, TextWriter.Null));
    }

    private string BuildError() => Assert.Throws<BuildException>(() => _site.Build())!.Message;
}
