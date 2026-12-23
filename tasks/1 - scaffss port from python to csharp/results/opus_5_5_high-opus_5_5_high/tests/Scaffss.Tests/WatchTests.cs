using System.Collections.Concurrent;
using System.Diagnostics;

namespace Scaffss.Tests;

public class WatchTests
{
    private const string BuildDone = "Construction complete";

    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RebuildLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(1);

    private TestSite _site;
    private CancellationTokenSource _cancellation;
    private Output _stdout;
    private Output _stderr;
    private Task<int>? _run;

    [SetUp]
    public void SetUp()
    {
        _site = new TestSite();
        _cancellation = new CancellationTokenSource();
        _stdout = new Output();
        _stderr = new Output();
        _run = null;

        _site.Write("components/footer.html", "<p>{{ version }}</p>\n");
        _site.Write("scaffold/index.html", "<h1>one</h1>\n{{{ footer.html }}}\n");
        _site.WriteConfig(new { version = "1.0" });
    }

    [TearDown]
    public void TearDown()
    {
        _cancellation.Cancel();
        try
        {
            if (_run is not null)
            {
                Assert.That(_run.Wait(PollTimeout), Is.True, "Run didn't return");
                _run.Dispose();
            }
        }
        finally
        {
            _cancellation.Dispose();
            _site.Dispose();
        }
    }

    [Test]
    public void BuildsAtStartupBeforeAnyChange()
    {
        StartAndWaitForInitialBuild();

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>one</h1>\n<p>1.0</p>\n"));
        Assert.That(RebuildCount, Is.Zero);
        Assert.That(_stderr.Text, Is.Empty);
    }

    [Test]
    public void ModifyingAPageRebuilds()
    {
        StartAndWaitForInitialBuild();

        AssertRebuildsAfter(() => _site.Write("scaffold/index.html", "<h1>two</h1>\n"));

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>two</h1>\n"));
    }

    [Test]
    public void ModifyingAComponentRebuilds()
    {
        StartAndWaitForInitialBuild();

        AssertRebuildsAfter(() => _site.Write("components/footer.html", "<p>new footer</p>\n"));

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>one</h1>\n<p>new footer</p>\n"));
    }

    [Test]
    public void EditingTheConfigRebuilds()
    {
        StartAndWaitForInitialBuild();

        AssertRebuildsAfter(() => _site.WriteConfig(new { version = "2.0" }));

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>one</h1>\n<p>2.0</p>\n"));
    }

    [Test]
    public void CreatingAPageRebuilds()
    {
        StartAndWaitForInitialBuild();

        AssertRebuildsAfter(() => _site.Write("scaffold/blog/post.html", "<p>post</p>\n"));

        Assert.That(_site.ReadOutput("blog/post.html"), Is.EqualTo("<p>post</p>\n"));
    }

    [Test]
    public void DeletingAPageRebuilds()
    {
        _site.Write("scaffold/old.html", "<p>old</p>\n");
        StartAndWaitForInitialBuild();
        Assert.That(_site.OutputPath("old.html"), Does.Exist);

        AssertRebuildsAfter(() => File.Delete(_site.InputPath("scaffold/old.html")));

        Assert.That(_site.OutputPath("old.html"), Does.Not.Exist);
        Assert.That(_site.OutputPath("index.html"), Does.Exist);
    }

    [Test]
    public void RenamingAPageRebuilds()
    {
        _site.Write("scaffold/old.html", "<p>page</p>\n");
        StartAndWaitForInitialBuild();

        AssertRebuildsAfter(
            () => File.Move(_site.InputPath("scaffold/old.html"), _site.InputPath("scaffold/new.html")));

        Assert.That(_site.OutputPath("old.html"), Does.Not.Exist);
        Assert.That(_site.ReadOutput("new.html"), Is.EqualTo("<p>page</p>\n"));
    }

    [Test]
    public void BurstOfWritesRebuildsOnce()
    {
        StartAndWaitForInitialBuild();

        AssertRebuildsAfter(() => WriteBurst("burst"));

        AssertNoMoreRebuilds(expected: 1);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>burst, write 5</h1>\n"));
    }

    /// <summary>
    /// The watcher looks for changes one debounce after each build, even without an event. Finding the start of a burst
    /// then mustn't build it before the burst is over.
    /// </summary>
    [TestCase(1)]
    [TestCase(2)]
    public void BurstStartingSomeDebouncesAfterABuildRebuildsOnce(int debounces)
    {
        long builtAt = 0;
        _stdout.OnLine = line =>
        {
            if (line == BuildDone)
            {
                Volatile.Write(ref builtAt, Stopwatch.GetTimestamp());
            }
        };
        StartAndWaitForInitialBuild();

        var rebuildsPerBurst = new List<int>();
        for (var offset = -2; offset < 10; offset++)
        {
            AssertRebuildsAfter(() => _site.Write("scaffold/index.html", $"<h1>before burst {offset}</h1>\n"));
            var rebuildsBefore = RebuildCount;

            var start = (Debounce * debounces) + TimeSpan.FromMilliseconds(offset);
            SpinWait.SpinUntil(() => Stopwatch.GetElapsedTime(Volatile.Read(ref builtAt)) >= start);
            WriteBurst($"burst {offset}");

            // Long enough for any second rebuild, which would follow within a debounce or so.
            Thread.Sleep(Debounce * 8);
            rebuildsPerBurst.Add(RebuildCount - rebuildsBefore);
            Assert.That(_site.ReadOutput("index.html"), Is.EqualTo($"<h1>burst {offset}, write 5</h1>\n"));
        }

        Assert.That(rebuildsPerBurst, Is.All.EqualTo(1));
        AssertNoMoreRebuilds(expected: rebuildsPerBurst.Count * 2);
    }

    /// <summary>
    /// The limit on how long a change waits must run from that change, not from the last build or from an event that
    /// turned out to change nothing.
    /// </summary>
    [Test]
    public void BurstLongAfterABuildAndAnUndoneChangeRebuildsOnce()
    {
        StartAndWaitForInitialBuild();
        _site.Write("scaffold/temporary.html", "<p>temporary</p>\n");
        File.Delete(_site.InputPath("scaffold/temporary.html"));

        // Also waits for longer than the limit.
        AssertNoMoreRebuilds(expected: 0);

        AssertRebuildsAfter(() => WriteBurst("burst"));

        AssertNoMoreRebuilds(expected: 1);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>burst, write 5</h1>\n"));
    }

    /// <summary>The limit must start again after each build, or it would split up the burst that follows.</summary>
    [Test]
    public void BurstJustAfterSteadyWritesWereBuiltRebuildsOnce()
    {
        StartAndWaitForInitialBuild();
        var stream = Stopwatch.StartNew();
        while (BuildCount < 2)
        {
            Assert.That(stream.Elapsed, Is.LessThan(PollTimeout), "The steady writes were never built");
            _site.Write("scaffold/index.html", $"<h1>{stream.Elapsed}</h1>\n");
            Thread.Sleep(20);
        }

        AssertRebuildsAfter(() => WriteBurst("burst"));

        AssertNoMoreRebuilds(expected: 2);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>burst, write 5</h1>\n"));
    }

    /// <summary>
    /// Covers writes that never leave a quiet debounce, and ones that do but change the input again before a second.
    /// </summary>
    [TestCase(100)]
    [TestCase(300)]
    public void SteadyWritesAreBuiltBeforeTheyStop(int gapMilliseconds)
    {
        // Read on the building thread, so that no other build can be writing the output.
        var builds = new ConcurrentQueue<(long FinishedAt, string Page)>();
        _stdout.OnLine = line =>
        {
            if (line == BuildDone)
            {
                builds.Enqueue((Stopwatch.GetTimestamp(), _site.ReadOutput("index.html")));
            }
        };

        // Longer than the other tests' debounce, so that a slow write doesn't leave enough quiet to settle.
        StartAndWaitForInitialBuild(debounce: TimeSpan.FromMilliseconds(200));

        var writes = new List<(long WrittenAt, string Page)>();
        var stream = Stopwatch.StartNew();
        while (stream.Elapsed < TimeSpan.FromSeconds(4))
        {
            var page = $"<h1>write {writes.Count}</h1>\n";
            _site.Write("scaffold/index.html", page);
            writes.Add((Stopwatch.GetTimestamp(), page));
            Thread.Sleep(gapMilliseconds);
        }

        WaitUntil(() => builds.Last().Page == writes[^1].Page, "the last write to be built");
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo(writes[^1].Page));

        // Each build reflects one write, and so supersedes all the earlier ones. A page read while it was being written
        // matches none.
        var built = builds
            .Select(build => (build.FinishedAt, Write: writes.FindIndex(write => write.Page == build.Page)))
            .Where(build => build.Write >= 0)
            .ToList();
        Assert.That(built[0].FinishedAt, Is.LessThan(writes[^1].WrittenAt), "Nothing was built during the writes");
        for (var i = 0; i < writes.Count; i++)
        {
            var finishedAt = built.First(build => build.Write >= i).FinishedAt;
            Assert.That(
                Stopwatch.GetElapsedTime(writes[i].WrittenAt, finishedAt), Is.LessThan(RebuildLimit), $"write {i}");
        }
    }

    [Test]
    public void EachRebuildStartsWithItsNumber()
    {
        StartAndWaitForInitialBuild();
        AssertRebuildsAfter(() => _site.Write("scaffold/index.html", "<h1>two</h1>\n"));
        AssertRebuildsAfter(() => _site.Write("scaffold/index.html", "<h1>three</h1>\n"));

        string[] build = ["Constructing [1] index.html", BuildDone];
        Assert.That(
            _stdout.Text.Split(Environment.NewLine, StringSplitOptions.RemoveEmptyEntries),
            Is.EqualTo((string[])[.. build, "Rebuild #1", .. build, "Rebuild #2", .. build]));
    }

    [Test]
    public void ChangeDuringTheInitialBuildIsBuilt()
    {
        _stdout.OnLine = line =>
        {
            if (line == BuildDone && RebuildCount == 0)
            {
                _site.Write("scaffold/index.html", "<h1>during</h1>\n");
            }
        };

        Start();
        WaitForBuilds(2);

        AssertNoMoreRebuilds(expected: 1);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>during</h1>\n"));
    }

    [TestCase("Constructing [1] index.html")]
    [TestCase(BuildDone)]
    public void ChangesDuringARebuildCauseOneMore(string duringLine)
    {
        _stdout.OnLine = line =>
        {
            if (line == duringLine && RebuildCount == 1)
            {
                _site.Write("scaffold/index.html", "<h1>during</h1>\n");
                _site.Write("scaffold/extra.html", "<p>during</p>\n");
            }
        };
        StartAndWaitForInitialBuild();

        _site.Write("scaffold/index.html", "<h1>before</h1>\n");
        WaitForBuilds(3);

        AssertNoMoreRebuilds(expected: 2);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>during</h1>\n"));
        Assert.That(_site.ReadOutput("extra.html"), Is.EqualTo("<p>during</p>\n"));
    }

    [Test]
    public void OutputInsideTheInputNeverTriggersARebuild()
    {
        var output = _site.InputPath("build");
        StartAndWaitForInitialBuild(output: output);
        AssertNoMoreRebuilds(expected: 0);

        File.WriteAllText(Path.Combine(output, "stray.html"), "<p>stray</p>\n");
        AssertNoMoreRebuilds(expected: 0);

        AssertRebuildsAfter(() => _site.Write("scaffold/index.html", "<h1>two</h1>\n"));
        AssertNoMoreRebuilds(expected: 1);
        Assert.That(Path.Combine(output, "stray.html"), Does.Not.Exist);
    }

    [Test]
    public void OutputIsRecognisedThroughARelativePathAndATrailingSlash()
    {
        var output = _site.InputPath("build");
        StartAndWaitForInitialBuild(
            input: _site.InputFolder + Path.DirectorySeparatorChar,
            output: Path.GetRelativePath(Environment.CurrentDirectory, output) + Path.DirectorySeparatorChar);

        File.WriteAllText(Path.Combine(output, "stray.html"), "<p>stray</p>\n");

        AssertNoMoreRebuilds(expected: 0);
    }

    [TestCase(true)]
    [TestCase(false)]
    [Platform(Exclude = "Win", Reason = "Creating symlinks needs extra rights")]
    public void OutputIsRecognisedThroughASymlink(bool linkTheInput)
    {
        var link = _site.OutputPath("link");
        Directory.CreateSymbolicLink(link, _site.InputFolder);
        var output = _site.InputPath("build");
        StartAndWaitForInitialBuild(
            input: linkTheInput ? link : _site.InputFolder,
            output: linkTheInput ? output : Path.Combine(link, "build"));

        File.WriteAllText(Path.Combine(output, "stray.html"), "<p>stray</p>\n");
        AssertNoMoreRebuilds(expected: 0);

        AssertRebuildsAfter(() => _site.Write("scaffold/index.html", "<h1>two</h1>\n"));
    }

    [Test]
    public void SiblingWithTheOutputNameAsAPrefixIsWatched()
    {
        StartAndWaitForInitialBuild(output: _site.InputPath("build"));

        AssertRebuildsAfter(() => _site.Write("build2/notes.txt", "notes\n"));
    }

    [Test]
    public void FailedRebuildIsReportedAndWatchingContinues()
    {
        StartAndWaitForInitialBuild();

        _site.Write("scaffold/index.html", "{{ missing }}\n");
        WaitUntil(() => _stderr.Text.Contains("Unknown variable 'missing'"), "the build error");
        Assert.That(_run!.IsCompleted, Is.False);

        AssertRebuildsAfter(() => _site.Write("scaffold/index.html", "<h1>fixed {{ version }}</h1>\n"));

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>fixed 1.0</h1>\n"));
        Assert.That(RebuildCount, Is.EqualTo(2));
        Assert.That(_run.IsCompleted, Is.False);
    }

    [Test]
    public void FailedInitialBuildIsReportedAndWatchingContinues()
    {
        _site.Write("config.json", "{not json");
        Start();
        WaitUntil(() => _stderr.Text.Contains("config.json is not valid JSON"), "the build error");

        AssertRebuildsAfter(() => _site.WriteConfig(new { version = "3.0" }), builds: 1);

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>one</h1>\n<p>3.0</p>\n"));
    }

    [Test]
    public void CancellingReturnsZero()
    {
        StartAndWaitForInitialBuild();

        var stopwatch = Stopwatch.StartNew();
        _cancellation.Cancel();

        Assert.That(_run!.Wait(PollTimeout), Is.True, "Run didn't return");
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
        Assert.That(_run.Result, Is.Zero);
    }

    /// <summary>Covers both waits for a change to settle: before and after the first look at it.</summary>
    [TestCase(0)]
    [TestCase(500)]
    [TestCase(1500)]
    public void CancellingWhileAChangeIsSettlingReturnsZero(int delayMilliseconds)
    {
        // Long enough that the change can't have been built by the time it's cancelled.
        StartAndWaitForInitialBuild(debounce: TimeSpan.FromSeconds(1));

        _site.Write("scaffold/index.html", "<h1>unsettled</h1>\n");
        Thread.Sleep(delayMilliseconds);
        var stopwatch = Stopwatch.StartNew();
        _cancellation.Cancel();

        Assert.That(_run!.Wait(PollTimeout), Is.True, "Run didn't return");
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
        Assert.That(_run.Result, Is.Zero);
        Assert.That(RebuildCount, Is.Zero);
        Assert.That(_stderr.Text, Is.Empty);
    }

    [Test]
    public void MissingInputFolderFailsWithAMessage()
    {
        var missing = _site.InputPath("nowhere");
        _site.WriteOutput("index.html", "last build");

        Start(input: missing);

        Assert.That(_run!.Wait(PollTimeout), Is.True, "Run didn't return");
        Assert.That(_run.Result, Is.EqualTo(1));
        Assert.That(_stderr.Text, Does.Contain(missing).And.Contain("doesn't exist"));
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("last build"));
    }

    [Test]
    [Platform(Exclude = "Win", Reason = "Windows won't move a folder that's being watched")]
    public void RemovingTheInputFolderKeepsTheLastBuild()
    {
        StartAndWaitForInitialBuild();

        var moved = _site.InputFolder + "-moved";
        Directory.Move(_site.InputFolder, moved);
        WaitUntil(() => _stderr.Text.Contains("doesn't exist"), "the missing folder error");

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>one</h1>\n<p>1.0</p>\n"));
        Assert.That(_run!.IsCompleted, Is.False);
    }

    [Test]
    [Platform(Exclude = "Win", Reason = "Windows has no kill -INT")]
    public void CtrlCExitsWithZero()
    {
        var tool = Path.Combine(TestContext.CurrentContext.TestDirectory, "Scaffss.dll");
        var startInfo = new ProcessStartInfo("dotnet", [tool, "-i", _site.InputFolder, "-o", _site.OutputFolder, "--watch"])
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        using var process = new Process { StartInfo = startInfo };
        process.OutputDataReceived += (_, e) => _stdout.Writer.WriteLine(e.Data);
        process.ErrorDataReceived += (_, e) => _stderr.Writer.WriteLine(e.Data);
        process.Start();
        try
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            WaitForBuilds(1);

            var stopwatch = Stopwatch.StartNew();
            using (var kill = Process.Start("kill", ["-INT", $"{process.Id}"]))
            {
                kill.WaitForExit();
                Assert.That(kill.ExitCode, Is.Zero, "kill failed");
            }

            Assert.That(process.WaitForExit(PollTimeout), Is.True, "the tool didn't exit");
            Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(5)));
            Assert.That(process.ExitCode, Is.Zero);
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

    private int RebuildCount => _stdout.CountLines(line => line.StartsWith("Rebuild #", StringComparison.Ordinal));

    private int BuildCount => _stdout.CountLines(line => line == BuildDone);

    private void Start(string? input = null, string? output = null, TimeSpan? debounce = null)
    {
        var options = new BuildOptions(input ?? _site.InputFolder, output ?? _site.OutputFolder, Watch: true);
        var token = _cancellation.Token;
        _run = Task.Factory.StartNew(
            () => Watcher.Run(options, _stdout.Writer, _stderr.Writer, debounce ?? Debounce, token),
            CancellationToken.None,
            TaskCreationOptions.LongRunning,
            TaskScheduler.Default);
    }

    private void StartAndWaitForInitialBuild(
        string? input = null, string? output = null, TimeSpan? debounce = null)
    {
        Start(input, output, debounce);
        WaitForBuilds(1);
    }

    /// <summary>Makes a change and checks that it's built within the limit, timed from when the change is done.</summary>
    /// <param name="change">The change to make.</param>
    /// <param name="builds">How many more builds must succeed.</param>
    private void AssertRebuildsAfter(Action change, int builds = 1)
    {
        var target = BuildCount + builds;
        change();
        var stopwatch = Stopwatch.StartNew();
        WaitForBuilds(target);
        Assert.That(stopwatch.Elapsed, Is.LessThan(RebuildLimit));
        Assert.That(RebuildCount, Is.Positive);
    }

    private void WriteBurst(string name)
    {
        for (var i = 1; i <= 5; i++)
        {
            _site.Write("scaffold/index.html", $"<h1>{name}, write {i}</h1>\n");
            Thread.Sleep(20);
        }
    }

    private void AssertNoMoreRebuilds(int expected)
    {
        Thread.Sleep(QuietPeriod);
        Assert.That(RebuildCount, Is.EqualTo(expected), _stdout.Text);
    }

    // Waits on the log rather than reading the output, which would get in the way of a build that's writing it.
    private void WaitForBuilds(int count) => WaitUntil(() => BuildCount >= count, $"build {count} to finish");

    private void WaitUntil(Func<bool> condition, string what)
    {
        if (!SpinWait.SpinUntil(condition, PollTimeout))
        {
            Assert.Fail($"Timed out waiting for {what}.\nstdout:\n{_stdout.Text}\nstderr:\n{_stderr.Text}");
        }
    }

    /// <summary>A writer whose text can be read while another thread is writing to it.</summary>
    private sealed class Output
    {
        private readonly StringWriter _text;

        public Output()
        {
            _text = new LineWriter(this);
            Writer = TextWriter.Synchronized(_text);
        }

        public TextWriter Writer { get; }

        /// <summary>Called on the writing thread after each line.</summary>
        public Action<string?>? OnLine { get; set; }

        public string Text
        {
            get
            {
                // The synchronized writer locks itself for every write.
                lock (Writer)
                {
                    return _text.ToString();
                }
            }
        }

        public int CountLines(Func<string, bool> predicate) =>
            Text.Split(Environment.NewLine).Count(predicate);

        private sealed class LineWriter(Output owner) : StringWriter
        {
            public override void WriteLine(string? value)
            {
                base.WriteLine(value);
                owner.OnLine?.Invoke(value);
            }
        }
    }
}
