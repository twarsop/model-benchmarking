using System.Text;

namespace Scaffss.Tests;

public class BuilderTests
{
    private TestSite _site = null!;

    [SetUp]
    public void SetUp() => _site = new TestSite();

    [TearDown]
    public void TearDown() => _site.Dispose();

    private BuildException BuildFails() => Assert.Throws<BuildException>(() => _site.Build())!;

    // Config loading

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
        _site.WriteConfig("""{"version": "1.0.0"}""");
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
        _site.WriteConfig(config);
        _site.Write("scaffold/index.html", "<p>hi</p>\n");
        var message = BuildFails().Message;
        Assert.That(message, Does.Contain("must contain a JSON object"));
        Assert.That(message, Does.Contain("config.json"));
    }

    [TestCase("{not json")]
    [TestCase("")]
    [TestCase("\uFEFF{}")]
    public void InvalidJsonFailsTheBuild(string config)
    {
        _site.WriteConfig(config);
        _site.Write("scaffold/index.html", "<p>hi</p>\n");
        Assert.That(BuildFails().Message, Does.Contain("config.json"));
    }

    // Substitution

    [Test]
    public void VariableInHtmlPage()
    {
        _site.WriteConfig("""{"title": "Home"}""");
        _site.Write("scaffold/index.html", "<title>{{ title }}</title>\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<title>Home</title>\n"));
    }

    [Test]
    public void VariableInCssPage()
    {
        _site.WriteConfig("""{"colour": "#fff"}""");
        _site.Write("scaffold/style.css", "body { color: {{ colour }}; }\n");
        _site.Build();
        Assert.That(_site.ReadOutput("style.css"), Is.EqualTo("body { color: #fff; }\n"));
    }

    [Test]
    public void WhitespaceInsideBracesIsOptional()
    {
        _site.WriteConfig("""{"v": "X"}""");
        _site.Write("scaffold/index.html", "{{v}}|{{ v }}|{{   v   }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("X|X|X\n"));
    }

    [Test]
    public void MultipleVariablesOnOneLine()
    {
        _site.WriteConfig("""{"a": "1", "b": "2"}""");
        _site.Write("scaffold/index.html", "{{ a }}-{{ b }}-{{ a }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("1-2-1\n"));
    }

    [Test]
    public void NonStringValuesUsePythonStr()
    {
        _site.WriteConfig("""{"n": 1, "f": 1.5, "t": true, "z": null}""");
        _site.Write("scaffold/index.html", "{{ n }} {{ f }} {{ t }} {{ z }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("1 1.5 True None\n"));
    }

    [TestCase("true", "True")]
    [TestCase("false", "False")]
    [TestCase("null", "None")]
    [TestCase("42", "42")]
    [TestCase("12345678901234567890", "12345678901234567890")]
    public void ValueRendersAsPythonStr(string json, string expected)
    {
        _site.WriteConfig($$"""{"v": {{json}}}""");
        _site.Write("scaffold/index.html", "{{ v }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo(expected + "\n"));
    }

    [Test]
    public void VariablesInComponentAreReplacedAndIndentationKept()
    {
        _site.WriteConfig("""{"year": "2026"}""");
        _site.Write("components/footer.html", "<footer>\n  (c) {{ year }}\n</footer>\n");
        _site.Write("scaffold/index.html", "<body>\n    {{{ footer.html }}}\n</body>\n");
        _site.Build();
        Assert.That(
            _site.ReadOutput("index.html"),
            Is.EqualTo("<body>\n    <footer>\n      (c) 2026\n    </footer>\n</body>\n"));
    }

    [Test]
    public void VariablesInNestedScaffoldFolder()
    {
        _site.WriteConfig("""{"v": "ok"}""");
        _site.Write("scaffold/blog/post.html", "{{ v }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("blog/post.html"), Is.EqualTo("ok\n"));
    }

    // Non-substitution

    [Test]
    public void ComponentIncludeIsNotTreatedAsVariable()
    {
        _site.WriteConfig("{}");
        _site.Write("components/comp.html", "<p>component</p>\n");
        _site.Write("scaffold/index.html", "{{{ comp.html }}}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>component</p>\n"));
    }

    // A component line is not expanded again, so it reaches variable substitution as written.
    [TestCase("""{"name": "replaced"}""")]
    [TestCase("{}")]
    public void TripleBraceTokensAreNeverTreatedAsVariables(string config)
    {
        _site.WriteConfig(config);
        _site.Write("components/outer.html", "{{{ name }}}\n");
        _site.Write("scaffold/index.html", "{{{ outer.html }}}\n{{{ name }}\n{{ name }}}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("{{{ name }}}\n{{{ name }}\n{{ name }}}\n"));
    }

    [Test]
    public void InvalidIdentifiersAreLeftAlone()
    {
        const string content = "{{ 1abc }} {{ a-b }} {{ }}\n";
        _site.WriteConfig("{}");
        _site.Write("scaffold/index.html", content);
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo(content));
    }

    [Test]
    public void ValuesAreNotExpandedRecursively()
    {
        _site.WriteConfig("""{"outer": "{{ inner }}", "inner": "nope"}""");
        _site.Write("scaffold/index.html", "{{ outer }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("{{ inner }}\n"));
    }

    [TestCase("app.js")]
    [TestCase("INDEX.HTML")]
    [TestCase(".html")]
    [TestCase(".css")]
    public void OtherFilesAreCopiedVerbatim(string name)
    {
        byte[] content = [0xEF, 0xBB, 0xBF, .. "'{{ version }}'\r\n"u8, 0x00, 0xFF];
        _site.WriteConfig("""{"version": "1.0.0"}""");
        _site.WriteBytes($"scaffold/{name}", content);
        _site.Build();
        Assert.That(_site.ReadOutputBytes(name), Is.EqualTo(content));
    }

    // Text handling

    [Test]
    public void LineEndingsAreNormalisedAndBomIsKept()
    {
        _site.WriteBytes("scaffold/index.html", [0xEF, 0xBB, 0xBF, .. "a\r\nb\rc"u8]);
        _site.Build();
        Assert.That(_site.ReadOutputBytes("index.html"), Is.EqualTo((byte[])[0xEF, 0xBB, 0xBF, .. "a\nb\nc"u8]));
    }

    [Test]
    public void IndentIsCountedInCodePoints()
    {
        // Other text on an include line is part of the component name.
        _site.Write("components/\U0001F600  comp.html", "x\ny");
        _site.Write("scaffold/index.html", "\U0001F600 {{{ comp.html }}}\nafter\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("  x\n  yafter\n"));
    }

    // Unknown variables and missing components

    [Test]
    public void UnknownVariableInPageNamesThePage()
    {
        _site.WriteConfig("{}");
        _site.Write("scaffold/index.html", "{{ missing }}\n");
        var message = BuildFails().Message;
        Assert.That(message, Does.Contain("Unknown variable 'missing'"));
        Assert.That(message, Does.Contain(Path.Combine("scaffold", "index.html")));
    }

    [Test]
    public void UnknownVariableWithoutConfigFileFails()
    {
        _site.Write("scaffold/index.html", "{{ missing }}\n");
        Assert.That(BuildFails().Message, Does.Contain("Unknown variable 'missing'"));
    }

    [Test]
    public void UnknownVariableInComponentNamesTheComponent()
    {
        _site.WriteConfig("{}");
        _site.Write("components/footer.html", "{{ missing }}\n");
        _site.Write("scaffold/index.html", "{{{ footer.html }}}\n");
        var message = BuildFails().Message;
        Assert.That(message, Does.Contain("Unknown variable 'missing'"));
        Assert.That(message, Does.Contain(Path.Combine("components", "footer.html")));
        Assert.That(message, Does.Not.Contain("index.html"));
    }

    [Test]
    public void MissingComponentNamesTheComponentAndPage()
    {
        _site.Write("scaffold/index.html", "{{{ nowhere.html }}}\n");
        var message = BuildFails().Message;
        Assert.That(message, Does.Contain("nowhere.html"));
        Assert.That(message, Does.Contain(Path.Combine("scaffold", "index.html")));
    }

    [Test]
    public void InvalidUtf8PageFails()
    {
        _site.WriteBytes("scaffold/index.html", [0xFF, 0xFE, 0x41]);
        Assert.That(BuildFails().Message, Does.Contain("index.html"));
    }

    // Output folder

    [Test]
    public void StaleOutputIsRemovedAndTheFolderKept()
    {
        _site.WriteOutput("stale.html", "old");
        _site.WriteOutput(".hidden", "old");
        _site.WriteOutput("stale/deeper/page.html", "old");
        _site.Write("scaffold/index.html", "new\n");
        _site.Build();
        Assert.That(Directory.Exists(_site.OutputFolder), Is.True);
        Assert.That(
            Directory.GetFileSystemEntries(_site.OutputFolder),
            Is.EqualTo(new[] { _site.OutputPath("index.html") }));
    }

    [Test]
    public void LinksInTheOutputAreRemovedWithoutFollowingThem()
    {
        var outside = Path.Combine(_site.Root, "outside");
        Directory.CreateDirectory(outside);
        File.WriteAllText(Path.Combine(outside, "keep.txt"), "keep");
        Directory.CreateSymbolicLink(_site.OutputPath("link"), outside);
        _site.Build();
        Assert.That(Directory.GetFileSystemEntries(_site.OutputFolder), Is.Empty);
        Assert.That(File.Exists(Path.Combine(outside, "keep.txt")), Is.True);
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
    public void TheOutputFolderIsEmptiedRatherThanRecreated()
    {
        if (OperatingSystem.IsWindows())
        {
            Assert.Ignore("Uses Unix file modes");
            return;
        }

        // A recreated folder would come back with the default mode.
        const UnixFileMode mode = UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute;
        File.SetUnixFileMode(_site.OutputFolder, mode);
        _site.WriteOutput("stale.html", "old");
        _site.Build();
        Assert.That(File.GetUnixFileMode(_site.OutputFolder), Is.EqualTo(mode));
    }

    [Test]
    public void EmptyScaffoldDirectoriesAreMirrored()
    {
        Directory.CreateDirectory(Path.Combine(_site.InputFolder, "scaffold", "empty", "inner"));
        _site.Build();
        Assert.That(Directory.Exists(_site.OutputPath("empty/inner")), Is.True);
    }

    [Test]
    public void EachFileAndCompletionAreLogged()
    {
        _site.Write("scaffold/index.html", "a\n");
        _site.Write("scaffold/blog/post.html", "b\n");
        Assert.That(
            _site.Build().ReplaceLineEndings("\n"),
            Is.EqualTo(
                "Constructing [1] index.html\n" +
                $"Constructing [2] {Path.Combine("blog", "post.html")}\n" +
                "Construction complete\n"));
    }
}
