using System.Collections.Concurrent;
using System.Diagnostics;

namespace Scaffss.Tests;

public class WatchTests
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RebuildLimit = TimeSpan.FromSeconds(2);
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(1);

    private TestSite _site;

    [SetUp]
    public void SetUp()
    {
        _site = new TestSite();
        _site.WriteConfig(new { version = "1" });
        _site.Write("components/header.html", "<h1>header</h1>\n");
        _site.Write("scaffold/index.html", "{{{ header.html }}}\n<p>{{ version }}</p>\n");
        _site.Write("scaffold/about.html", "about");
    }

    [TearDown]
    public void TearDown() => _site.Dispose();

    // Rebuilding on changes

    [Test]
    public void BuildsOnceAtStartup()
    {
        // The input was written just before the watcher starts, so this also covers events replayed from then
        using var session = Watch();
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>header</h1>\n<p>1</p>\n"));
        session.AssertNoFurtherRebuild(0);
        Assert.That(session.Log.Split("Construction complete"), Has.Length.EqualTo(2));
    }

    [Test]
    public void ModifyingAPageRebuilds() => AssertRebuilds(
        () => _site.Write("scaffold/about.html", "changed"),
        () => _site.ReadOutput("about.html") == "changed");

    [Test]
    public void ModifyingAComponentRebuilds() => AssertRebuilds(
        () => _site.Write("components/header.html", "<h1>changed</h1>\n"),
        () => _site.ReadOutput("index.html") == "<h1>changed</h1>\n<p>1</p>\n");

    [Test]
    public void EditingTheConfigRebuilds() => AssertRebuilds(
        () => _site.WriteConfig(new { version = "2" }),
        () => _site.ReadOutput("index.html") == "<h1>header</h1>\n<p>2</p>\n");

    [Test]
    public void CreatingAPageRebuilds() => AssertRebuilds(
        () => _site.Write("scaffold/blog/new.html", "new"),
        () => _site.ReadOutput("blog/new.html") == "new");

    [Test]
    public void DeletingAPageRebuilds() => AssertRebuilds(
        () => File.Delete(_site.InputPath("scaffold/about.html")),
        () => !File.Exists(_site.OutputPath("about.html")) && File.Exists(_site.OutputPath("index.html")));

    [Test]
    public void RenamingAPageRebuilds() => AssertRebuilds(
        () => File.Move(_site.InputPath("scaffold/about.html"), _site.InputPath("scaffold/contact.html")),
        () => !File.Exists(_site.OutputPath("about.html")) && _site.ReadOutput("contact.html") == "about");

    [Test]
    public void CreatingAnEmptyFolderRebuilds() => AssertRebuilds(
        () => Directory.CreateDirectory(_site.InputPath("scaffold/empty")),
        () => Directory.Exists(_site.OutputPath("empty")));

    [Test]
    public void BurstOfWritesRebuildsOnce()
    {
        // The writes are 20 ms apart, so this needs more slack than the tests' debounce in case a sleep overruns
        using var session = Watch(defaultDebounce: true);
        session.AssertNoFurtherRebuild(0);
        for (var i = 1; i <= 5; i++)
        {
            _site.Write("scaffold/about.html", $"write {i}");
            Thread.Sleep(20);
        }

        session.WaitForRebuild(() => _site.ReadOutput("about.html") == "write 5");
        session.AssertNoFurtherRebuild(1);
    }

    [Test]
    public void ContinuousChangesDoNotHoldUpRebuilds()
    {
        var clock = Stopwatch.StartNew();
        var rebuildTimes = new ConcurrentQueue<TimeSpan>();
        using var session = Watch(defaultDebounce: true, onLine: line =>
        {
            if (line.StartsWith("Rebuild #", StringComparison.Ordinal))
            {
                rebuildTimes.Enqueue(clock.Elapsed);
            }
        });
        session.AssertNoFurtherRebuild(0);

        // Much more often than the debounce, so the input folder is never quiet for long enough
        using var stop = new ManualResetEventSlim();
        var writes = 0;
        var noise = Task.Run(() =>
        {
            while (!stop.Wait(TimeSpan.FromMilliseconds(50)))
            {
                _site.Write("noise.log", $"write {Interlocked.Increment(ref writes)}");
            }
        });
        try
        {
            WaitFor(() => Volatile.Read(ref writes) >= 3, "the first unrelated writes");
            foreach (var content in new[] { "first", "second" })
            {
                _site.Write("scaffold/about.html", content);
                session.WaitForRebuild(() => _site.ReadOutput("about.html") == content);
            }

            var writesSoFar = Volatile.Read(ref writes);
            WaitFor(() => Volatile.Read(ref writes) > writesSoFar, "another unrelated write");

            // Each wait should end about 1 s after its first event. The average allows for one delayed or early rebuild
            WaitFor(() => rebuildTimes.Count >= 5, "five rebuilds");
            var times = rebuildTimes.ToArray();
            var averageGap = (times[4] - times[0]) / 4;
            Assert.That(averageGap, Is.InRange(TimeSpan.FromSeconds(0.7), TimeSpan.FromSeconds(1.5)));
        }
        finally
        {
            stop.Set();
            noise.Wait();
        }
    }

    [Test]
    public void ChangesDuringTheInitialBuildAreNotLost()
    {
        using var session = Watch(onLine: line =>
        {
            if (line == "Construction complete" && !File.Exists(_site.InputPath("scaffold/late.html")))
            {
                _site.Write("scaffold/late.html", "late");
            }
        });
        session.WaitForRebuild(() => _site.ReadOutput("late.html") == "late");
        session.AssertNoFurtherRebuild(1);
    }

    [Test]
    public void ChangesDuringARebuildCauseExactlyOneMore()
    {
        var rebuilding = false;
        using var session = Watch(onLine: line =>
        {
            if (line == "Rebuild #1")
            {
                rebuilding = true;
            }
            else if (line == "Construction complete" && rebuilding)
            {
                rebuilding = false;
                for (var i = 1; i <= 3; i++)
                {
                    // Longer than the debounce, so a build could start between the writes if builds could overlap
                    _site.Write("scaffold/about.html", $"during {i}");
                    Thread.Sleep(2 * Debounce);
                }
            }
        });
        _site.Write("scaffold/about.html", "before");
        session.WaitForRebuild(() => _site.ReadOutput("about.html") == "during 3");
        session.AssertNoFurtherRebuild(2);
    }

    // Folders

    [Test]
    public void OutputInsideTheInputDoesNotTriggerRebuilds()
    {
        var output = _site.InputPath("build");
        using var session = Watch(output: output);
        session.AssertNoFurtherRebuild(0);

        File.WriteAllText(Path.Combine(output, "stray.html"), "stray");
        File.Delete(Path.Combine(output, "about.html"));
        Directory.CreateDirectory(Path.Combine(output, "folder"));
        session.AssertNoFurtherRebuild(0);

        _site.Write("scaffold/about.html", "changed");
        session.WaitForRebuild(() => File.ReadAllText(Path.Combine(output, "about.html")) == "changed");
        session.AssertNoFurtherRebuild(1);
    }

    [TestCase("scaffold/build")]
    [TestCase("scaffold/blog/build")]
    public void OutputInsideTheScaffoldFolderDoesNotTriggerRebuilds(string folder)
    {
        _site.Write("scaffold/blog/post.html", "post");
        var output = _site.InputPath(folder);
        using var session = Watch(output: output);
        session.AssertNoFurtherRebuild(0);

        _site.Write("scaffold/about.html", "changed");
        session.WaitForRebuild(() => File.ReadAllText(Path.Combine(output, "about.html")) == "changed");
        session.AssertNoFurtherRebuild(1);
        Assert.That(File.ReadAllText(Path.Combine(output, "blog/post.html")), Is.EqualTo("post"));
    }

    [Test]
    public void CreatingTheOutputsParentFoldersDoesNotTriggerARebuild()
    {
        using var session = Watch(output: _site.InputPath("dist/nested/site"));
        session.AssertNoFurtherRebuild(0);

        // Only the folders themselves are ignored, not what else is in them
        _site.Write("dist/other.txt", "other");
        session.WaitForRebuild(() => File.Exists(_site.InputPath("dist/nested/site/about.html")));
        session.AssertNoFurtherRebuild(1);
    }

    [TestCase("caf\u00e9", "cafe\u0301")]
    [TestCase("cafe\u0301", "caf\u00e9")]
    [Platform("MacOsX")]
    public void OutputInsideTheInputIsRecognisedInAnotherUnicodeForm(string nameOnDisk, string nameInOption)
    {
        Directory.CreateDirectory(_site.InputPath(nameOnDisk));
        using var session = Watch(output: _site.InputPath(nameInOption));
        session.AssertNoFurtherRebuild(0);
        _site.Write("scaffold/about.html", "changed");
        session.WaitForRebuild(() => File.ReadAllText(_site.InputPath($"{nameOnDisk}/about.html")) == "changed");
        session.AssertNoFurtherRebuild(1);
    }

    [Test]
    public void FolderNamedLikeTheOutputIsStillWatched()
    {
        using var session = Watch(output: _site.InputPath("scaff"));
        _site.Write("scaffold/about.html", "changed");
        session.WaitForRebuild(() => File.ReadAllText(_site.InputPath("scaff/about.html")) == "changed");
    }

    [Test]
    public void RelativeAndTrailingSlashFoldersWork()
    {
        var input = Path.GetRelativePath(Environment.CurrentDirectory, _site.InputFolder);
        using var session = Watch(input: input + "/", output: input + "/build/");
        session.AssertNoFurtherRebuild(0);
        _site.Write("scaffold/about.html", "changed");
        session.WaitForRebuild(() => File.ReadAllText(_site.InputPath("build/about.html")) == "changed");
        session.AssertNoFurtherRebuild(1);
    }

    [TestCase(true)]
    [TestCase(false)]
    [Platform(Exclude = "Win")]
    public void OutputInsideTheInputIsRecognisedThroughALink(bool linkedInput)
    {
        var link = _site.InputFolder + "-link";
        Directory.CreateSymbolicLink(link, _site.InputFolder);
        using var session = Watch(
            input: linkedInput ? link : _site.InputFolder,
            output: Path.Combine(linkedInput ? _site.InputFolder : link, "build"));
        session.AssertNoFurtherRebuild(0);
        _site.Write("scaffold/about.html", "changed");
        session.WaitForRebuild(() => File.ReadAllText(_site.InputPath("build/about.html")) == "changed");
        session.AssertNoFurtherRebuild(1);
    }

    [Test]
    public void MissingInputFolderReturnsOneAndKeepsTheOutput()
    {
        _site.WriteOutput("keep.html", "last build");
        var stderr = new StringWriter();
        var options = new BuildOptions(_site.InputPath("missing"), _site.OutputFolder, true);
        Assert.Multiple(() =>
        {
            Assert.That(Watcher.Run(options, new StringWriter(), stderr, CancellationToken.None), Is.EqualTo(1));
            Assert.That(stderr.ToString(), Does.Contain(options.InputFolder));
            Assert.That(_site.ReadOutput("keep.html"), Is.EqualTo("last build"));
        });
    }

    // Errors

    [Test]
    public void FailedRebuildKeepsWatchingAndRecovers()
    {
        using var session = Watch();
        _site.Write("scaffold/about.html", "{{ missing }}");
        WaitFor(() => session.Errors.Contains("Unknown variable 'missing'"), "the error on stderr");
        Assert.That(session.IsRunning);

        _site.Write("scaffold/about.html", "fixed");
        session.WaitForRebuild(() => _site.ReadOutput("about.html") == "fixed");
        Assert.That(session.IsRunning);
    }

    [Test]
    public void FailedInitialBuildKeepsWatchingAndRecovers()
    {
        _site.Write("config.json", "{not json");
        using var session = new Session(_site.InputFolder, _site.OutputFolder, Debounce, null);
        WaitFor(() => session.Errors.Contains("not valid JSON"), "the error on stderr");
        session.AssertNoFurtherRebuild(0);

        _site.WriteConfig(new { version = "2" });
        session.WaitForRebuild(() => _site.ReadOutput("index.html") == "<h1>header</h1>\n<p>2</p>\n");
    }

    // Stopping

    [Test]
    public void CancellingReturnsZero()
    {
        using var session = Watch();
        var stopwatch = Stopwatch.StartNew();
        Assert.Multiple(() =>
        {
            Assert.That(session.Stop(), Is.Zero);
            Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
        });
    }

    [Test]
    [Platform(Exclude = "Win")]
    public void CtrlCExitsWithZero()
    {
        var tool = Path.Combine(TestContext.CurrentContext.TestDirectory, "Scaffss.dll");
        var start = new ProcessStartInfo("dotnet", [tool, "-i", _site.InputFolder, "-o", _site.OutputFolder, "--watch"])
        {
            RedirectStandardOutput = true,
        };
        using var process = Process.Start(start)!;
        try
        {
            var built = new ManualResetEventSlim();
            var rebuilt = new ManualResetEventSlim();
            process.OutputDataReceived += (_, e) =>
            {
                if (e.Data == "Construction complete")
                {
                    built.Set();
                }
                else if (e.Data == "Rebuild #1")
                {
                    rebuilt.Set();
                }
            };
            process.BeginOutputReadLine();
            Assert.That(built.Wait(TimeSpan.FromSeconds(30)), "The initial build didn't finish");

            // Shows that it's SIGINT that ends the process, not the end of a single build
            _site.Write("scaffold/about.html", "changed");
            Assert.That(rebuilt.Wait(PollTimeout), "The tool isn't watching");

            using (var kill = Process.Start("kill", ["-INT", $"{process.Id}"]))
            {
                kill.WaitForExit();
            }

            Assert.That(process.WaitForExit(TimeSpan.FromSeconds(5)), "Still running 5 s after SIGINT");
            Assert.That(process.ExitCode, Is.Zero);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill();
            }
        }
    }

    private void AssertRebuilds(Action change, Func<bool> outputIsRight)
    {
        using var session = Watch();

        // The watcher looks for changes once after the initial build. Wait that out, so only an event can prompt this
        session.AssertNoFurtherRebuild(0);
        change();
        session.WaitForRebuild(outputIsRight);
    }

    /// <summary>Starts watching and waits for the initial build.</summary>
    private Session Watch(string? input = null, string? output = null, bool defaultDebounce = false, Action<string>? onLine = null)
    {
        var session = new Session(input ?? _site.InputFolder, output ?? _site.OutputFolder, defaultDebounce ? null : Debounce, onLine);
        WaitFor(() => session.Log.Contains("Construction complete"), "the initial build");
        return session;
    }

    /// <summary>Polls until the condition holds, and returns how long that took.</summary>
    private static TimeSpan WaitFor(Func<bool> condition, string description)
    {
        var stopwatch = Stopwatch.StartNew();
        while (!Holds())
        {
            if (stopwatch.Elapsed > PollTimeout)
            {
                Assert.Fail($"Timed out waiting for {description}");
            }

            Thread.Sleep(10);
        }

        return stopwatch.Elapsed;

        bool Holds()
        {
            try
            {
                return condition();
            }
            catch (IOException)
            {
                // The output file is missing, or is being written
                return false;
            }
        }
    }

    /// <summary>A Watcher.Run on a background task. Dispose stops it.</summary>
    private sealed class Session : IDisposable
    {
        private readonly CancellationTokenSource _cancellation = new();
        private readonly StringWriter _log;
        private readonly StringWriter _errors = new();
        private readonly TextWriter _stdout;
        private readonly TextWriter _stderr;
        private readonly Task<int> _run;

        public Session(string input, string output, TimeSpan? debounce, Action<string>? onLine)
        {
            _log = new HookedWriter(onLine);
            _stdout = TextWriter.Synchronized(_log);
            _stderr = TextWriter.Synchronized(_errors);
            var options = new BuildOptions(input, output, true);
            _run = Task.Run(() => debounce is { } value
                ? Watcher.Run(options, _stdout, _stderr, _cancellation.Token, value)
                : Watcher.Run(options, _stdout, _stderr, _cancellation.Token));
        }

        public string Log => Read(_stdout, _log);

        public string Errors => Read(_stderr, _errors);

        public bool IsRunning => !_run.IsCompleted;

        private int Rebuilds => Log.Split('\n').Count(line => line.StartsWith("Rebuild #", StringComparison.Ordinal));

        /// <summary>Waits for a finished rebuild with the right output, and checks that it was fast enough.</summary>
        public void WaitForRebuild(Func<bool> outputIsRight)
        {
            var elapsed = WaitFor(
                () => Rebuilds > 0 && Log.TrimEnd().EndsWith("Construction complete", StringComparison.Ordinal) && outputIsRight(),
                "a rebuild with the right output");
            Assert.That(elapsed, Is.LessThan(RebuildLimit));
        }

        public void AssertNoFurtherRebuild(int expectedRebuilds)
        {
            Thread.Sleep(QuietPeriod);
            Assert.Multiple(() =>
            {
                Assert.That(Rebuilds, Is.EqualTo(expectedRebuilds), Log);
                Assert.That(IsRunning);
            });
        }

        public int Stop()
        {
            _cancellation.Cancel();
            Assert.That(_run.Wait(PollTimeout), "Run didn't return after being cancelled");
            return _run.Result;
        }

        public void Dispose()
        {
            Stop();
            _cancellation.Dispose();
        }

        // The synchronized wrapper locks itself for each write, but doesn't pass on ToString
        private static string Read(TextWriter synchronized, StringWriter writer)
        {
            lock (synchronized)
            {
                return writer.ToString();
            }
        }
    }

    /// <summary>Calls back on the watcher's own thread after each line, to act at a known point in a build.</summary>
    private sealed class HookedWriter(Action<string>? onLine) : StringWriter
    {
        public override void WriteLine(string? value)
        {
            base.WriteLine(value);
            onLine?.Invoke(value!);
        }
    }
}
