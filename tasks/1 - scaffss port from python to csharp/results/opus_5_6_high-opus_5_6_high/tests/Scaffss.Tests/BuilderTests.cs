namespace Scaffss.Tests;

public class BuilderTests
{
    private TestSite _site;

    [SetUp]
    public void SetUp() => _site = new TestSite();

    [TearDown]
    public void TearDown() => _site.Dispose();

    private string BuildFails() => Assert.Throws<BuildException>(() => _site.Build())!.Message;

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
        Assert.That(BuildFails(), Does.Contain("must contain a JSON object").And.Contain("config.json"));
    }

    [TestCase("{not json")]
    [TestCase("")]
    [TestCase("\ufeff{}")]
    public void InvalidJsonFailsTheBuild(string config)
    {
        _site.Write("config.json", config);
        _site.Write("scaffold/index.html", "<p>hi</p>\n");
        Assert.That(BuildFails(), Does.Contain("config.json is not valid JSON"));
    }

    [Test]
    public void BrokenConfigLeavesTheLastBuildInPlace()
    {
        _site.WriteOutput("index.html", "last build");
        _site.Write("config.json", "{not json");
        BuildFails();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("last build"));
    }

    [Test]
    public void LastOfDuplicateConfigNamesWins()
    {
        _site.Write("config.json", """{"v": "first", "v": "last"}""");
        _site.Write("scaffold/index.html", "{{ v }}");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("last"));
    }

    // Substitution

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
        _site.Write("scaffold/index.html", "{{v}}|{{ v }}|{{   v   }}|{{\t\u001c\u00a0v\u0085}}\n");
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

    [TestCase("1", "1")]
    [TestCase("42", "42")]
    [TestCase("-7", "-7")]
    [TestCase("-0", "0")]
    [TestCase("12345678901234567890", "12345678901234567890")]
    [TestCase("true", "True")]
    [TestCase("false", "False")]
    [TestCase("null", "None")]
    [TestCase("1.5", "1.5")]
    [TestCase("2.0", "2.0")]
    [TestCase("1e2", "100.0")]
    [TestCase("1234567890123456.5", "1234567890123456.5")]
    [TestCase("1e15", "1000000000000000.0")]
    [TestCase("1e16", "1e+16")]
    [TestCase("-12345678901234568.0", "-1.2345678901234568e+16")]
    [TestCase("1e17", "1e+17")]
    [TestCase("0.00001", "1e-05")]
    [TestCase("\"\"", "")]
    [TestCase("\"caf\\u00e9 $1 \\\\\"", "café $1 \\")]
    public void ValuesAreFormattedAsPythonStr(string json, string expected)
    {
        _site.Write("config.json", $$"""{"v": {{json}}}""");
        _site.Write("scaffold/index.html", "<{{ v }}>\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo($"<{expected}>\n"));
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
    public void VariablesInNestedScaffoldFolder()
    {
        _site.WriteConfig(new { v = "ok" });
        _site.Write("scaffold/blog/post.html", "{{ v }}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("blog/post.html"), Is.EqualTo("ok\n"));
    }

    // Non-substitution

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
    public void TripleBracedNameIsNotTreatedAsVariable()
    {
        // In a component, where an include isn't expanded, and where one half of an include is missing
        _site.WriteConfig(new { x = "no" });
        _site.Write("components/comp.html", "{{{ x }}}\n");
        _site.Write("scaffold/index.html", "{{{ comp.html }}}\n{{{ x }}\n{{ x }}}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("{{{ x }}}\n{{{ x }}\n{{ x }}}\n"));
    }

    [Test]
    public void InvalidIdentifiersAreLeftAlone()
    {
        _site.WriteConfig(new { });
        const string content = "{{ 1abc }} {{ a-b }} {{ }}\n";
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
    public void OtherFileTypesAreCopiedVerbatim()
    {
        _site.WriteConfig(new { version = "1.0.0" });
        _site.Write("scaffold/app.js", "const v = '{{ version }}';\n");
        _site.Build();
        Assert.That(_site.ReadOutput("app.js"), Is.EqualTo("const v = '{{ version }}';\n"));
    }

    [Test]
    public void BinaryFilesAreCopiedByteForByte()
    {
        byte[] content = [0x00, 0xff, 0x0d, 0x0a, 0x0d, 0xc3, 0x28, 0x80];
        _site.WriteBytes("scaffold/image.png", content);
        _site.Build();
        Assert.That(_site.ReadOutputBytes("image.png"), Is.EqualTo(content));
    }

    [TestCase(".html")]
    [TestCase("page.HTML")]
    [TestCase("page.html.bak")]
    [TestCase("page.htm")]
    [TestCase("html")]
    public void OnlyExactCssAndHtmlExtensionsAreProcessed(string name)
    {
        _site.Write($"scaffold/{name}", "{{ missing }}\r\n");
        _site.Build();
        Assert.That(_site.ReadOutput(name), Is.EqualTo("{{ missing }}\r\n"));
    }

    // Unknown variables

    [Test]
    public void UnknownVariableInPageNamesThePage()
    {
        _site.WriteConfig(new { });
        _site.Write("scaffold/index.html", "{{ missing }}\n");
        Assert.That(BuildFails(), Does.Contain("Unknown variable 'missing'").And.Contain("scaffold/index.html"));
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
        Assert.That(
            BuildFails(),
            Does.Contain("Unknown variable 'missing'").And.Contain("components/footer.html").And.Not.Contain("index.html"));
    }

    // Components

    [Test]
    public void MissingComponentNamesTheComponentAndPage()
    {
        _site.Write("scaffold/index.html", "{{{ nope.html }}}\n");
        Assert.That(BuildFails(), Does.Contain("'nope.html'").And.Contain("scaffold/index.html"));
    }

    [Test]
    public void ComponentNameIsStrippedAsPythonDoes()
    {
        _site.Write("components/comp.html", "ok");
        _site.Write("scaffold/index.html", "\u001f{{{\u001c\u00a0comp.html\t}}} \u001d\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo(" ok"));
    }

    [Test]
    public void ComponentIsIndentedByCodePointsBeforeTheFirstBrace()
    {
        // The rest of the host line counts towards the component's name, so the name has the emoji in it
        _site.Write("components/\U0001F600comp.html", "a\nb\n");
        _site.Write("scaffold/index.html", "\t\U0001F600{{{comp.html}}}\n");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("  a\n  b\n"));
    }

    [Test]
    public void ComponentWithoutTrailingNewlineRunsIntoTheNextLine()
    {
        _site.Write("components/comp.html", "<b>");
        _site.Write("scaffold/index.html", "{{{ comp.html }}}\n<i>");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<b><i>"));
    }

    // Text handling

    [Test]
    public void LineEndingsAreNormalised()
    {
        _site.Write("components/comp.html", "x\r\ny\rz\n");
        _site.Write("scaffold/index.html", "a\r\nb\rc\n\r\n {{{ comp.html }}}\r\nd\u2028e\u0085f");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("a\nb\nc\n\n x\n y\n z\nd\u2028e\u0085f"));
    }

    [Test]
    public void ByteOrderMarksAreKeptButNotAdded()
    {
        _site.Write("scaffold/with.html", "\ufeffé\n");
        _site.Write("scaffold/without.html", "é\n");
        _site.Build();
        Assert.Multiple(() =>
        {
            Assert.That(_site.ReadOutputBytes("with.html"), Is.EqualTo(new byte[] { 0xef, 0xbb, 0xbf, 0xc3, 0xa9, 0x0a }));
            Assert.That(_site.ReadOutputBytes("without.html"), Is.EqualTo(new byte[] { 0xc3, 0xa9, 0x0a }));
        });
    }

    [Test]
    public void InvalidUtf8FailsTheBuildAndNamesTheFile()
    {
        _site.WriteBytes("scaffold/index.html", [0xc3, 0x28]);
        Assert.That(BuildFails(), Does.Contain("scaffold/index.html"));
    }

    // Output folder

    [Test]
    public void EverythingAlreadyInTheOutputFolderIsDeleted()
    {
        _site.WriteOutput("stale.html", "old");
        _site.WriteOutput(".hidden", "old");
        _site.WriteOutput("stale/deep/page.html", "old");
        _site.Write("scaffold/index.html", "new");
        _site.Build();
        Assert.That(
            Directory.GetFileSystemEntries(_site.OutputFolder),
            Is.EqualTo(new[] { _site.OutputPath("index.html") }));
    }

    [Test]
    public void OutputFolderItselfIsKept()
    {
        // The output folder is a link here, which wouldn't survive being deleted and created again
        Directory.Delete(_site.OutputFolder);
        Directory.CreateDirectory(_site.InputPath("target"));
        Directory.CreateSymbolicLink(_site.OutputFolder, _site.InputPath("target"));
        _site.WriteOutput("stale.html", "old");
        _site.Build();
        Assert.Multiple(() =>
        {
            Assert.That(new DirectoryInfo(_site.OutputFolder).LinkTarget, Is.EqualTo(_site.InputPath("target")));
            Assert.That(Directory.GetFileSystemEntries(_site.OutputFolder), Is.Empty);
        });
    }

    [Test]
    public void MissingOutputFolderIsCreated()
    {
        Directory.Delete(_site.OutputFolder);
        _site.Write("scaffold/index.html", "new");
        _site.Build();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("new"));
    }

    [TestCase("build", true)]
    [TestCase("build", false)]
    [TestCase("blog/build", true)]
    [TestCase("blog/build", false)]
    [TestCase("blog/deep/er/build", false)]
    public void OutputInsideTheScaffoldFolderBuildsTheSameEachTime(string folder, bool exists)
    {
        var output = _site.InputPath($"scaffold/{folder}");
        _site.WriteConfig(new { v = "ok" });
        _site.Write("scaffold/index.html", "{{ v }}");
        _site.Write("scaffold/aaa/page.html", "a {{ v }}");
        _site.Write("scaffold/blog/post.html", "b {{ v }}");
        _site.Write("scaffold/zzz/page.html", "z {{ v }}");
        if (exists)
        {
            _site.Write($"scaffold/{folder}/stale/page.html", "old");
        }

        var first = BuildAndRead();
        var second = BuildAndRead();
        Assert.Multiple(() =>
        {
            Assert.That(first["index.html"], Is.EqualTo("ok"));
            Assert.That(first["aaa/page.html"], Is.EqualTo("a ok"));
            Assert.That(first["blog/post.html"], Is.EqualTo("b ok"));
            Assert.That(first["zzz/page.html"], Is.EqualTo("z ok"));
            Assert.That(first.Keys, Has.None.Contains("stale"));
            Assert.That(second, Is.EqualTo(first));

            // As in the Python version, the output folder is a scaffold folder too, so it's copied into itself once
            Assert.That(first[$"{folder}/index.html"], Is.EqualTo("ok"));
            Assert.That(first.Keys, Has.None.Contains($"{folder}/{folder}"));
        });

        Dictionary<string, string> BuildAndRead()
        {
            SiteBuilder.Build(_site.InputFolder, output, TextWriter.Null);
            return Directory.GetFiles(output, "*", SearchOption.AllDirectories)
                .ToDictionary(file => Path.GetRelativePath(output, file), File.ReadAllText);
        }
    }

    [Test]
    public void DeletingALinkInTheOutputFolderKeepsItsTarget()
    {
        _site.Write("elsewhere/keep.txt", "keep");
        Directory.CreateSymbolicLink(_site.OutputPath("link"), _site.InputPath("elsewhere"));
        _site.WriteOutput("folder/page.html", "old");
        Directory.CreateSymbolicLink(_site.OutputPath("folder/link"), _site.InputPath("elsewhere"));
        _site.Build();
        Assert.Multiple(() =>
        {
            Assert.That(Directory.GetFileSystemEntries(_site.OutputFolder), Is.Empty);
            Assert.That(File.Exists(_site.InputPath("elsewhere/keep.txt")), Is.True);
        });
    }

    [Test]
    public void EmptyFoldersAreMirrored()
    {
        Directory.CreateDirectory(_site.InputPath("scaffold/a/b"));
        _site.Build();
        Assert.That(Directory.Exists(_site.OutputPath("a/b")), Is.True);
    }

    [Test]
    public void LinkedFilesAreCopiedAndLinkedFoldersSkipped()
    {
        _site.Write("elsewhere/page.txt", "linked");
        File.CreateSymbolicLink(_site.InputPath("scaffold/page.txt"), _site.InputPath("elsewhere/page.txt"));
        Directory.CreateSymbolicLink(_site.InputPath("scaffold/folder"), _site.InputPath("elsewhere"));
        _site.Build();
        Assert.Multiple(() =>
        {
            Assert.That(_site.ReadOutput("page.txt"), Is.EqualTo("linked"));
            Assert.That(Directory.Exists(_site.OutputPath("folder")), Is.False);
        });
    }

    [Test]
    public void OutputPathThatIsAFileFailsTheBuild()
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
        Assert.That(
            _site.Build(),
            Is.EqualTo("Constructing [1] index.html\nConstructing [2] blog/post.html\nConstruction complete\n"));
    }
}
