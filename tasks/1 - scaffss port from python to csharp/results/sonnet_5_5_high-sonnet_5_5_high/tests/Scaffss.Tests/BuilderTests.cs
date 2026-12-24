using System.Text;

namespace Scaffss.Tests;

public abstract class SiteTestBase
{
    protected TestSite Site { get; private set; } = null!;

    [SetUp]
    public void CreateSite() => Site = new TestSite();

    [TearDown]
    public void DisposeSite() => Site.Dispose();

    protected BuildException BuildFails()
    {
        var ex = Assert.Throws<BuildException>(() => Site.Build());
        Assert.That(ex, Is.Not.Null);
        return ex!;
    }
}

/// <summary>Tests for <see cref="SiteBuilder"/>, grouped into nested fixtures.</summary>
public static class BuilderTests
{
    [TestFixture]
    public class ConfigLoadingTests : SiteTestBase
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
            Site.WriteConfig("""{"version": "1.0.0"}""");
            Site.Write("scaffold/index.html", "<p>{{ version }}</p>\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("<p>1.0.0</p>\n"));
        }

        [TestCase("[1, 2]")]
        [TestCase("\"text\"")]
        [TestCase("42")]
        [TestCase("null")]
        public void NonObjectConfigIsRejected(string json)
        {
            Site.WriteConfig(json);
            Site.Write("scaffold/index.html", "<p>hi</p>\n");
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("must contain a JSON object"));
        }

        [Test]
        public void InvalidJsonFailsTheBuild()
        {
            Site.WriteConfig("{not json");
            Site.Write("scaffold/index.html", "<p>hi</p>\n");
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("config.json"));
        }

        [Test]
        public void InvalidConfigLeavesExistingOutputUntouched()
        {
            Site.WriteOutput("keep.html", "keep");
            Site.WriteConfig("{not json");
            Site.Write("scaffold/index.html", "<p>hi</p>\n");
            BuildFails();
            Assert.That(Site.OutputFileExists("keep.html"), Is.True);
        }
    }

    [TestFixture]
    public class SubstitutionTests : SiteTestBase
    {
        [Test]
        public void VariableInHtmlPage()
        {
            Site.WriteConfig("""{"title": "Home"}""");
            Site.Write("scaffold/index.html", "<title>{{ title }}</title>\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("<title>Home</title>\n"));
        }

        [Test]
        public void VariableInCssPage()
        {
            Site.WriteConfig("""{"colour": "#fff"}""");
            Site.Write("scaffold/style.css", "body { color: {{ colour }}; }\n");
            Site.Build();
            Assert.That(Site.ReadOutput("style.css"), Is.EqualTo("body { color: #fff; }\n"));
        }

        [Test]
        public void WhitespaceInsideBracesIsOptional()
        {
            Site.WriteConfig("""{"v": "X"}""");
            Site.Write("scaffold/index.html", "{{v}}|{{ v }}|{{   v   }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("X|X|X\n"));
        }

        [Test]
        public void MultipleVariablesOnOneLine()
        {
            Site.WriteConfig("""{"a": "1", "b": "2"}""");
            Site.Write("scaffold/index.html", "{{ a }}-{{ b }}-{{ a }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("1-2-1\n"));
        }

        [Test]
        public void NonStringValuesUsePythonStr()
        {
            // Booleans and null render as Python's True/False/None, as the original tool did.
            Site.WriteConfig("""{"n": 1, "f": 1.5, "t": true, "z": null}""");
            Site.Write("scaffold/index.html", "{{ n }} {{ f }} {{ t }} {{ z }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("1 1.5 True None\n"));
        }

        [Test]
        public void TrueFalseNullAndIntegersRenderLikePython()
        {
            Site.WriteConfig("""{"t": true, "f": false, "z": null, "n": 42, "big": 12345678901234567890}""");
            Site.Write("scaffold/index.html", "{{ t }}|{{ f }}|{{ z }}|{{ n }}|{{ big }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("True|False|None|42|12345678901234567890\n"));
        }

        [Test]
        public void FloatsRenderLikePython()
        {
            Site.WriteConfig("""{"a": 1.0, "b": 0.1, "c": -2.5, "d": 1e16, "e": 1.5e-7, "f": 100.25}""");
            Site.Write("scaffold/index.html", "{{ a }} {{ b }} {{ c }} {{ d }} {{ e }} {{ f }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("1.0 0.1 -2.5 1e+16 1.5e-07 100.25\n"));
        }

        [Test]
        public void ArraysAndObjectsRenderLikePython()
        {
            Site.WriteConfig("""{"list": [1, "a", true, null], "obj": {"k": 2.5}}""");
            Site.Write("scaffold/index.html", "{{ list }} {{ obj }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("[1, 'a', True, None] {'k': 2.5}\n"));
        }

        [Test]
        public void VariablesInComponentAreReplacedAndIndentationKept()
        {
            Site.WriteConfig("""{"year": "2026"}""");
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
            Site.WriteConfig("""{"v": "ok"}""");
            Site.Write("scaffold/blog/post.html", "{{ v }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput(Path.Combine("blog", "post.html")), Is.EqualTo("ok\n"));
        }

        [Test]
        public void UnicodeValuesAreWrittenAsUtf8()
        {
            Site.WriteConfig("""{"name": "Zoë \u2603"}""");
            Site.Write("scaffold/index.html", "{{ name }}\n");
            Site.Build();
            Assert.That(Site.ReadOutputBytes("index.html"), Is.EqualTo(Encoding.UTF8.GetBytes("Zoë \u2603\n")));
        }
    }

    [TestFixture]
    public class NonSubstitutionTests : SiteTestBase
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
            Site.WriteConfig("""{"outer": "{{ inner }}", "inner": "nope"}""");
            Site.Write("scaffold/index.html", "{{ outer }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("{{ inner }}\n"));
        }

        [Test]
        public void ComponentsAreNotExpandedRecursively()
        {
            Site.WriteConfig("{}");
            Site.Write("components/inner.html", "<p>inner</p>\n");
            Site.Write("components/outer.html", "<div>\n{{{ inner.html }}}\n</div>\n");
            Site.Write("scaffold/index.html", "{{{ outer.html }}}\n");
            Site.Build();
            // The component line containing {{{ ... }}} is not a host line, so it is written as-is.
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("<div>\n{{{ inner.html }}}\n</div>\n"));
        }

        [Test]
        public void OtherFileTypesAreCopiedVerbatim()
        {
            Site.WriteConfig("""{"version": "1.0.0"}""");
            Site.Write("scaffold/app.js", "const v = '{{ version }}';\n");
            Site.Build();
            Assert.That(Site.ReadOutput("app.js"), Is.EqualTo("const v = '{{ version }}';\n"));
        }

        [Test]
        public void BinaryFilesAreCopiedByteForByte()
        {
            var bytes = new byte[] { 0xFF, 0xFE, 0x00, 0x0D, 0x0A, 0x0D, 0x80, 0x7B, 0x7B };
            Site.WriteBytes("scaffold/img/logo.png", bytes);
            Site.Build();
            Assert.That(Site.ReadOutputBytes(Path.Combine("img", "logo.png")), Is.EqualTo(bytes));
        }

        [Test]
        public void UppercaseExtensionAndBareDotfileAreNotProcessed()
        {
            Site.WriteConfig("{}");
            Site.Write("scaffold/PAGE.HTML", "{{ nope }}\n");
            Site.Write("scaffold/.html", "{{ nope }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("PAGE.HTML"), Is.EqualTo("{{ nope }}\n"));
            Assert.That(Site.ReadOutput(".html"), Is.EqualTo("{{ nope }}\n"));
        }

        [Test]
        public void LineWithBothTripleBracesIsAlwaysAnInclude()
        {
            Site.WriteConfig("""{"v": "X"}""");
            Site.Write("scaffold/index.html", "{{{ v }} {{ v }}}\n");
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("'v }} {{ v'"));
        }
    }

    [TestFixture]
    public class IncludeBehaviourTests : SiteTestBase
    {
        [Test]
        public void IndentationIsColumnOfFirstBraceAndAppliesToEveryComponentLine()
        {
            Site.Write("components/c.html", "a\n\nb\n");
            Site.Write("scaffold/index.html", "   {{{ c.html }}}  \nafter\n");
            Site.Build();
            // The whole host line is replaced; each component line (even the empty one) gets 3 spaces.
            // (Anything else on the line would become part of the component name.)
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("   a\n   \n   b\nafter\n"));
        }

        [Test]
        public void ComponentWithoutTrailingNewlineJoinsTheNextLine()
        {
            Site.Write("components/c.html", "<b>bold</b>");
            Site.Write("scaffold/index.html", "  {{{ c.html }}}\nnext\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("  <b>bold</b>next\n"));
        }

        [Test]
        public void HostLineWithoutTrailingNewlineEndsWithoutOne()
        {
            Site.Write("components/c.html", "line\n");
            Site.Write("scaffold/index.html", "<p>\n{{{ c.html }}}");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("<p>\nline\n"));
        }

        [Test]
        public void FileWithoutTrailingNewlineIsKeptAsIs()
        {
            Site.WriteConfig("""{"v": "X"}""");
            Site.Write("scaffold/index.html", "a\n{{ v }}");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("a\nX"));
        }

        [Test]
        public void EmptyComponentAddsNothing()
        {
            Site.Write("components/empty.html", "");
            Site.Write("scaffold/index.html", "a\n  {{{ empty.html }}}\nb\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("a\nb\n"));
        }

        [Test]
        public void ComponentCanLiveInASubfolder()
        {
            Site.Write("components/parts/nav.html", "<nav/>\n");
            Site.Write("scaffold/index.html", "  {{{ parts/nav.html }}}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("  <nav/>\n"));
        }

        [Test]
        public void IncludeInCssFileIsExpanded()
        {
            Site.Write("components/vars.css", "a { b: c; }\n");
            Site.Write("scaffold/style.css", "@media {\n\t{{{ vars.css }}}\n}\n");
            Site.Build();
            // A tab counts as one column, so one space of indentation.
            Assert.That(Site.ReadOutput("style.css"), Is.EqualTo("@media {\n a { b: c; }\n}\n"));
        }

        [Test]
        public void HostLineWithTwoIncludesUsesTheTextBetweenAllBraces()
        {
            Site.Write("components/ab.html", "AB\n");
            Site.Write("scaffold/index.html", "{{{ a }}}{{{ b }}}\n");
            // "{{{ a }}}{{{ b }}}" with all braces removed is "a  b", which is not a component.
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("'a  b'"));
        }

        [Test]
        public void VariablesFollowingTheIncludeColumnAreInjectedIntoComponentLinesOnly()
        {
            Site.WriteConfig("""{"v": "X"}""");
            Site.Write("components/c.html", "{{ v }}\n");
            Site.Write("scaffold/index.html", "  {{{ c.html }}}\n{{ v }}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("  X\nX\n"));
        }

        [Test]
        public void CrLfAndLoneCrAreNormalisedToLf()
        {
            Site.WriteConfig("""{"v": "X"}""");
            Site.Write("components/c.html", "one\r\ntwo\rthree\r\n");
            Site.Write("scaffold/index.html", "a\r\n {{{ c.html }}}\r\n{{ v }}\rend\r\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo("a\n one\n two\n three\nX\nend\n"));
        }

        [Test]
        public void Utf8BomIsKept()
        {
            Site.WriteBytes("scaffold/index.html", [0xEF, 0xBB, 0xBF, (byte)'h', (byte)'i', (byte)'\n']);
            Site.Build();
            Assert.That(Site.ReadOutputBytes("index.html"), Is.EqualTo(new byte[] { 0xEF, 0xBB, 0xBF, (byte)'h', (byte)'i', (byte)'\n' }));
        }

        [Test]
        public void OutputIsWrittenWithoutAddingABom()
        {
            Site.Write("scaffold/index.html", "hi\n");
            Site.Build();
            Assert.That(Site.ReadOutputBytes("index.html"), Is.EqualTo("hi\n"u8.ToArray()));
        }

        [Test]
        public void IndentCountsCodePointsNotUtf16Units()
        {
            // Everything on the line but the braces is the component name, so the file name carries the emoji.
            // U+1F600 is one code point (two UTF-16 units), so the first '{' is at column 1.
            Site.Write("components/\U0001F600 c.html", "x\n");
            Site.Write("scaffold/index.html", "\U0001F600{{{ c.html }}}\n");
            Site.Build();
            Assert.That(Site.ReadOutput("index.html"), Is.EqualTo(" x\n"));
        }
    }

    [TestFixture]
    public class OutputTests : SiteTestBase
    {
        [Test]
        public void StaleFileAndSubdirectoryInOutputAreRemoved()
        {
            Site.WriteOutput("stale.html", "old");
            Site.WriteOutput("old-dir/nested/stale.css", "old");
            Site.CreateOutputDirectory("empty-old-dir");
            Site.Write("scaffold/index.html", "new\n");

            Site.Build();

            Assert.That(Site.OutputEntries(), Is.EqualTo(new[] { "index.html" }));
            Assert.That(Site.OutputDirectoryExists(), Is.True);
        }

        [Test]
        public void MissingOutputFolderIsCreated()
        {
            using var site = new TestSite(createOutputFolder: false);
            site.Write("scaffold/index.html", "hi\n");
            Assert.That(site.OutputDirectoryExists(), Is.False);

            site.Build();

            Assert.That(site.ReadOutput("index.html"), Is.EqualTo("hi\n"));
        }

        [Test]
        public void MissingNestedOutputFolderIsCreated()
        {
            using var site = new TestSite(createOutputFolder: false);
            site.Write("scaffold/index.html", "hi\n");
            var nested = Path.Combine(site.Root, "a", "b", "out");

            SiteBuilder.Build(site.InputFolder, nested, new StringWriter());

            Assert.That(File.ReadAllText(Path.Combine(nested, "index.html")), Is.EqualTo("hi\n"));
        }

        [Test]
        public void EmptyOutputFolderWithNoScaffoldFilesStaysEmpty()
        {
            Site.WriteOutput("stale.txt", "old");
            Site.Build();
            Assert.That(Site.OutputEntries(), Is.Empty);
            Assert.That(Site.OutputDirectoryExists(), Is.True);
        }

        [Test]
        public void EmptyDirectoriesAreMirrored()
        {
            Site.CreateInputDirectory("scaffold/empty/deeper");
            Site.Write("scaffold/a/b/page.html", "x\n");
            Site.Build();
            Assert.That(
                Site.OutputEntries(),
                Is.EqualTo(new[] { "a", "a/b", "a/b/page.html", "empty", "empty/deeper" }));
        }

        [Test]
        public void OutputFolderInsideInputFolderWorks()
        {
            using var site = new TestSite(outputInsideInput: true);
            site.WriteOutput("stale.html", "old");
            site.Write("scaffold/index.html", "hi\n");
            site.Build();
            Assert.That(site.OutputEntries(), Is.EqualTo(new[] { "index.html" }));
            Assert.That(File.Exists(Path.Combine(site.InputFolder, "scaffold", "index.html")), Is.True);
        }

        [Test]
        public void ComponentsAndConfigAreNotCopiedToOutput()
        {
            Site.WriteConfig("{}");
            Site.Write("components/c.html", "c\n");
            Site.Write("scaffold/index.html", "{{{ c.html }}}\n");
            Site.Build();
            Assert.That(Site.OutputEntries(), Is.EqualTo(new[] { "index.html" }));
        }

        [Test]
        public void LogsEachFileAndCompletion()
        {
            Site.Write("scaffold/a.html", "a\n");
            Site.Write("scaffold/sub/b.css", "b\n");
            var log = Site.Build();
            var lines = log.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
            Assert.That(lines, Is.EqualTo(new[]
            {
                "Constructing [1] a.html",
                "Constructing [2] " + Path.Combine("sub", "b.css"),
                "Construction complete",
            }));
        }
    }

    [TestFixture]
    public class BuildErrorTests : SiteTestBase
    {
        [Test]
        public void UnknownVariableInPageNamesTheVariableAndPage()
        {
            Site.WriteConfig("{}");
            Site.Write("scaffold/index.html", "{{ missing }}\n");
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("Unknown variable 'missing'"));
            Assert.That(ex.Message, Does.Contain(Path.Combine("scaffold", "index.html")));
        }

        [Test]
        public void UnknownVariableWithoutConfigFileFails()
        {
            Site.Write("scaffold/index.html", "{{ missing }}\n");
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("Unknown variable 'missing'"));
        }

        [Test]
        public void UnknownVariableInComponentNamesTheComponent()
        {
            Site.WriteConfig("{}");
            Site.Write("components/footer.html", "{{ missing }}\n");
            Site.Write("scaffold/index.html", "{{{ footer.html }}}\n");
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("Unknown variable 'missing'"));
            Assert.That(ex.Message, Does.Contain(Path.Combine("components", "footer.html")));
            Assert.That(ex.Message, Does.Not.Contain("index.html"));
        }

        [Test]
        public void MissingComponentNamesTheComponentAndPage()
        {
            Site.Write("scaffold/index.html", "{{{ nope.html }}}\n");
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("nope.html"));
            Assert.That(ex.Message, Does.Contain(Path.Combine("scaffold", "index.html")));
        }

        [Test]
        public void EmptyComponentNameFailsAsMissing()
        {
            Site.Write("scaffold/index.html", "{{{ }}}\n");
            BuildFails();
        }

        [Test]
        public void MissingScaffoldFolderFailsWithoutTouchingOutput()
        {
            Directory.Delete(Path.Combine(Site.InputFolder, "scaffold"));
            Site.WriteOutput("keep.html", "keep");
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("scaffold"));
            Assert.That(Site.OutputFileExists("keep.html"), Is.True);
        }

        [Test]
        public void InvalidUtf8InPageFailsTheBuild()
        {
            Site.WriteBytes("scaffold/index.html", [0xFF, 0xFE, 0x41]);
            var ex = BuildFails();
            Assert.That(ex.Message, Does.Contain("index.html"));
        }

        [Test]
        public void OutputFolderThatIsAFileFailsTheBuild()
        {
            using var site = new TestSite(createOutputFolder: false);
            site.Write("scaffold/index.html", "x\n");
            File.WriteAllText(site.OutputFolder, "not a folder");
            Assert.Throws<BuildException>(() => site.Build());
        }
    }
}
