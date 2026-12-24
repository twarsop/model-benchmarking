using System.Diagnostics;
using System.Globalization;

namespace Scaffss.Tests;

public class WatchTests
{
    private const string Complete = "Construction complete";

    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan Timeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RebuildLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan Quiet = TimeSpan.FromSeconds(1);

    private TestSite _site = null!;
    private CancellationTokenSource _cancellation = null!;
    private Log _stdout = null!;
    private Log _stderr = null!;
    private Task<int>? _run;

    [SetUp]
    public void SetUp()
    {
        _site = new TestSite();
        _site.Write("scaffold/index.html", "{{{ header.html }}}\n{{ title }}\nbody\n");
        _site.Write("scaffold/other.html", "other\n");
        _site.Write("components/header.html", "header\n");
        _site.WriteConfig(new { title = "one" });
        _cancellation = new CancellationTokenSource();
        _stdout = new Log();
        _stderr = new Log();
        _run = null;
    }

    [TearDown]
    public void TearDown()
    {
        _cancellation.Cancel();
        var stopped = _run?.Wait(Timeout) ?? true;
        if (stopped)
        {
            // Disposing a task that is still running throws.
            _run?.Dispose();
        }

        _cancellation.Dispose();
        _site.Dispose();
        Assert.That(stopped, Is.True, "the watcher did not stop");
    }

    [Test]
    public void BuildsAtStartupBeforeAnyChange()
    {
        StartAndWaitForTheInitialBuild();

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("header\none\nbody\n"));
        Assert.That(_site.ReadOutput("other.html"), Is.EqualTo("other\n"));
        Assert.That(Rebuilds, Is.Zero);
    }

    [Test]
    public void RebuildsWhenAPageIsModified()
    {
        StartAndWaitForTheInitialBuild();

        AssertRebuilds(
            () => _site.Write("scaffold/other.html", "changed\n"),
            () => _site.ReadOutput("other.html") == "changed\n");
    }

    [Test]
    public void RebuildsWhenAComponentIsModified()
    {
        StartAndWaitForTheInitialBuild();

        AssertRebuilds(
            () => _site.Write("components/header.html", "new header\n"),
            () => _site.ReadOutput("index.html") == "new header\none\nbody\n");
    }

    [Test]
    public void RebuildsWhenTheConfigIsEdited()
    {
        StartAndWaitForTheInitialBuild();

        AssertRebuilds(
            () => _site.WriteConfig(new { title = "two" }),
            () => _site.ReadOutput("index.html") == "header\ntwo\nbody\n");
    }

    [TestCase("new.html")]
    [TestCase("blog/new.html")]
    public void RebuildsWhenAPageIsCreated(string page)
    {
        StartAndWaitForTheInitialBuild();

        AssertRebuilds(
            () => _site.Write($"scaffold/{page}", "new\n"),
            () => _site.ReadOutput(page) == "new\n");
    }

    [Test]
    public void RebuildsWhenAPageIsDeleted()
    {
        StartAndWaitForTheInitialBuild();

        AssertRebuilds(
            () => File.Delete(_site.InputPath("scaffold/other.html")),
            () => !File.Exists(_site.OutputPath("other.html")));
    }

    [Test]
    public void RebuildsWhenAPageIsRenamed()
    {
        StartAndWaitForTheInitialBuild();

        AssertRebuilds(
            () => File.Move(_site.InputPath("scaffold/other.html"), _site.InputPath("scaffold/renamed.html")),
            () => !File.Exists(_site.OutputPath("other.html")) && _site.ReadOutput("renamed.html") == "other\n");
    }

    [Test]
    public void RebuildsWhenAComponentOrTheConfigIsCreatedDeletedOrRenamed()
    {
        StartAndWaitForTheInitialBuild();
        var header = _site.InputPath("components/header.html");
        var spare = _site.InputPath("components/spare.html");
        var config = _site.InputPath("config.json");
        const string noHeader = "Component 'header.html' not found";
        const string noTitle = "Unknown variable 'title'";

        // A removal shows up as the error from the build it triggers.
        void AssertReports(Action change, string error)
        {
            int Reports() => _stderr.Lines.Count(line => line.Contains(error, StringComparison.Ordinal));
            var reports = Reports();
            var elapsed = Stopwatch.StartNew();

            change();
            WaitFor(() => Reports() > reports);

            Assert.That(elapsed.Elapsed, Is.LessThan(RebuildLimit));
        }

        AssertReports(() => File.Move(header, spare), noHeader);
        AssertRebuilds(
            () => _site.Write("components/header.html", "created\n"),
            () => _site.ReadOutput("index.html") == "created\none\nbody\n");
        AssertReports(() => File.Delete(header), noHeader);
        AssertRebuilds(
            () => File.Move(spare, header),
            () => _site.ReadOutput("index.html") == "header\none\nbody\n");

        AssertReports(() => File.Delete(config), noTitle);
        AssertRebuilds(
            () => _site.WriteConfig(new { title = "two" }),
            () => _site.ReadOutput("index.html") == "header\ntwo\nbody\n");
        AssertReports(() => File.Move(config, config + ".bak"), noTitle);
        AssertRebuilds(
            () => File.Move(config + ".bak", config),
            () => _site.ReadOutput("index.html") == "header\ntwo\nbody\n");
    }

    [Test]
    public void ABurstOfWritesCausesExactlyOneRebuild()
    {
        // The default debounce: with 50 ms, one late event on a busy machine would split the burst.
        Start(() => Watcher.Run(Options(), _stdout.Writer, _stderr.Writer, _cancellation.Token));
        WaitForTheInitialBuild();

        for (var i = 1; i <= 5; i++)
        {
            _site.Write("scaffold/other.html", $"write {i}\n");
            if (i < 5)
            {
                Thread.Sleep(20);
            }
        }

        WaitFor(() => Rebuilds > 0 && Idle && OutputIs("other.html", "write 5\n"));
        Thread.Sleep(Quiet);
        Assert.That(Rebuilds, Is.EqualTo(1), _stdout.Text);
    }

    [Test]
    public void ChangesDuringABuildCauseExactlyOneMoreBuild()
    {
        var builds = 0;
        _stdout = new Log(line =>
        {
            if (line != Complete || ++builds > 2)
            {
                return;
            }

            _site.Write("scaffold/other.html", $"during build {builds}\n");
            _site.Write($"scaffold/added-{builds}.html", "added\n");

            // Stands in for a slow build, so the events arrive while it is still running.
            Thread.Sleep(300);
        });
        Start();

        WaitFor(() => Rebuilds >= 2 && _stdout.Count(Complete) == 3);
        Thread.Sleep(Quiet);

        Assert.That(Rebuilds, Is.EqualTo(2), _stdout.Text);
        Assert.That(_stdout.Lines.Where(IsRebuild), Is.EqualTo(new[] { "Rebuild #1", "Rebuild #2" }));
        Assert.That(_site.ReadOutput("other.html"), Is.EqualTo("during build 2\n"));
        Assert.That(_site.ReadOutput("added-2.html"), Is.EqualTo("added\n"));
    }

    [TestCase("out")]
    [TestCase("build/site")]
    public void ChangesInAnOutputFolderInsideTheInputAreIgnored(string output)
    {
        var folder = _site.InputPath(output);
        AssertOutputIsIgnored(_site.InputFolder, folder, folder);
    }

    // The temp folder is under /var, a link to /private/var, and the filesystem ignores case.
    [TestCase("", "/private", "out")]
    [TestCase("/private", "", "out")]
    [TestCase("", "", "OUT")]
    [TestCase("", "/private", "Out")]
    public void TheOutputFolderIsIgnoredHoweverItIsSpelledOnMacOs(string inputPrefix, string outputPrefix, string name)
    {
        Assume.That(OperatingSystem.IsMacOS(), Is.True);
        Assume.That(_site.InputFolder, Does.StartWith("/var/"));
        var folder = _site.InputPath("out");
        Directory.CreateDirectory(folder);

        AssertOutputIsIgnored(inputPrefix + _site.InputFolder, outputPrefix + _site.InputPath(name), folder);
    }

    [Test]
    [Platform(Exclude = "Win")]
    public void TheOutputFolderIsIgnoredWhenReachedThroughALink()
    {
        var folder = _site.InputPath("out");
        Directory.CreateDirectory(folder);
        var link = Path.Combine(_site.Root, "link");
        Directory.CreateSymbolicLink(link, folder);

        AssertOutputIsIgnored(_site.InputFolder, link, folder);
    }

    [Test]
    public void AFailingBuildIsReportedAndTheNextChangeRebuilds()
    {
        StartAndWaitForTheInitialBuild();

        _site.Write("scaffold/index.html", "{{ nope }}\n");
        WaitFor(() => _stderr.Text.Contains("Unknown variable 'nope'", StringComparison.Ordinal));
        Assert.That(_run!.IsCompleted, Is.False);

        AssertRebuilds(
            () => _site.Write("scaffold/index.html", "fixed {{ title }}\n"),
            () => _site.ReadOutput("index.html") == "fixed one\n");
    }

    [Test]
    public void AFailingInitialBuildKeepsWatching()
    {
        _site.Write("scaffold/index.html", "{{ nope }}\n");
        Start();
        WaitFor(() => _stderr.Text.Contains("Unknown variable 'nope'", StringComparison.Ordinal));

        AssertRebuilds(
            () => _site.Write("scaffold/index.html", "fixed\n"),
            () => _site.ReadOutput("index.html") == "fixed\n");
    }

    [Test]
    public void CancellingReturnsZero()
    {
        StartAndWaitForTheInitialBuild();

        _cancellation.Cancel();

        Assert.That(_run!.Wait(RebuildLimit), Is.True);
        Assert.That(_run.Result, Is.Zero);
    }

    [Test]
    public void AMissingInputFolderReturnsOne()
    {
        var options = new BuildOptions(_site.InputPath("nowhere"), _site.OutputFolder, Watch: true);

        Start(() => Watcher.Run(options, _stdout.Writer, _stderr.Writer, _cancellation.Token, Debounce));

        Assert.That(_run!.Wait(Timeout), Is.True);
        Assert.That(_run.Result, Is.EqualTo(1));
        Assert.That(_stderr.Text, Does.Contain("Input folder not found"));
    }

    [Test]
    [Platform(Exclude = "Win")]
    public void CtrlCStopsTheToolWithExitCodeZero()
    {
        var start = new ProcessStartInfo(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH") ?? "dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        var tool = Path.Combine(TestContext.CurrentContext.TestDirectory, "Scaffss.dll");
        foreach (var argument in new[] { tool, "-i", _site.InputFolder, "-o", _site.OutputFolder, "--watch" })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = Process.Start(start)!;
        try
        {
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    _stdout.Writer.WriteLine(e.Data);
                }
            };
            process.ErrorDataReceived += (_, e) =>
            {
                if (e.Data is not null)
                {
                    _stderr.Writer.WriteLine(e.Data);
                }
            };
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            WaitForTheInitialBuild();

            using (var kill = Process.Start("kill", ["-INT", process.Id.ToString(CultureInfo.InvariantCulture)]))
            {
                kill.WaitForExit();
            }

            Assert.That(process.WaitForExit(Timeout), Is.True, "still running after SIGINT");
            Assert.That(process.ExitCode, Is.Zero, _stderr.Text);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
                process.WaitForExit();
            }
        }
    }

    private int Rebuilds => _stdout.Lines.Count(IsRebuild);

    // No build is part way through, as far as the log shows.
    private bool Idle => _stdout.Lines.LastOrDefault() == Complete;

    private static bool IsRebuild(string line) => line.StartsWith("Rebuild #", StringComparison.Ordinal);

    private BuildOptions Options() => new(_site.InputFolder, _site.OutputFolder, Watch: true);

    private void Start() => Start(Options());

    private void Start(BuildOptions options) =>
        Start(() => Watcher.Run(options, _stdout.Writer, _stderr.Writer, _cancellation.Token, Debounce));

    private void Start(Func<int> run) => _run = Task.Factory.StartNew(
        run,
        CancellationToken.None,
        TaskCreationOptions.LongRunning,
        TaskScheduler.Default);

    private void StartAndWaitForTheInitialBuild()
    {
        Start();
        WaitForTheInitialBuild();
    }

    private void WaitForTheInitialBuild() => WaitFor(() => _stdout.Count(Complete) > 0);

    private bool OutputIs(string page, string content) => Holds(() => _site.ReadOutput(page) == content);

    /// <summary>Makes a change and waits, within the time limit, for a build whose output reflects it.</summary>
    private void AssertRebuilds(Action change, Func<bool> reflected)
    {
        var builds = _stdout.Count(Complete);
        var rebuilds = Rebuilds;
        var elapsed = Stopwatch.StartNew();

        change();
        WaitFor(() => _stdout.Count(Complete) > builds && Rebuilds > rebuilds && Idle && Holds(reflected));

        Assert.That(elapsed.Elapsed, Is.LessThan(RebuildLimit));
    }

    private void AssertOutputIsIgnored(string input, string output, string folderOnDisk)
    {
        Start(new BuildOptions(input, output, Watch: true));
        WaitForTheInitialBuild();
        Thread.Sleep(Quiet);
        Assert.That(Rebuilds, Is.Zero, "the initial build triggered a rebuild");

        File.WriteAllText(Path.Combine(folderOnDisk, "direct.txt"), "written into the output\n");
        Thread.Sleep(Quiet);
        Assert.That(Rebuilds, Is.Zero, "writing into the output triggered a rebuild");

        // Still watching, and the rebuild's own output does not trigger another.
        var page = Path.Combine(folderOnDisk, "other.html");
        AssertRebuilds(
            () => _site.Write("scaffold/other.html", "changed\n"),
            () => File.ReadAllText(page) == "changed\n");
        Thread.Sleep(Quiet);
        Assert.That(Rebuilds, Is.EqualTo(1), _stdout.Text);
    }

    // Output files come and go while a build is running.
    private static bool Holds(Func<bool> condition)
    {
        try
        {
            return condition();
        }
        catch (IOException)
        {
            return false;
        }
    }

    private void WaitFor(Func<bool> condition)
    {
        var elapsed = Stopwatch.StartNew();
        var met = condition();
        while (!met && elapsed.Elapsed < Timeout)
        {
            Thread.Sleep(10);
            met = condition();
        }

        Assert.That(met, Is.True, $"timed out\nstdout:\n{_stdout.Text}\nstderr:\n{_stderr.Text}");
    }

    /// <summary>A writer that can be read while the watcher is writing to it.</summary>
    private sealed class Log
    {
        private readonly LineWriter _text;

        public Log(Action<string>? onLine = null)
        {
            _text = new LineWriter(onLine);
            Writer = TextWriter.Synchronized(_text);
        }

        public TextWriter Writer { get; }

        public string Text
        {
            get
            {
                // The synchronized wrapper locks on itself.
                lock (Writer)
                {
                    return _text.ToString();
                }
            }
        }

        public string[] Lines => Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries);

        public int Count(string line) => Lines.Count(candidate => candidate == line);

        private sealed class LineWriter(Action<string>? onLine) : StringWriter
        {
            public override void WriteLine(string? value)
            {
                base.WriteLine(value);
                onLine?.Invoke(value ?? "");
            }
        }
    }
}
