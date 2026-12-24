using System.Diagnostics;
using System.Text.RegularExpressions;

namespace Scaffss.Tests;

public class WatchTests
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(50);

    // How long to poll for something before giving up, and the limit the acceptance criteria set on a rebuild.
    private static readonly TimeSpan PollLimit = TimeSpan.FromSeconds(5);
    private static readonly TimeSpan RebuildLimit = TimeSpan.FromSeconds(2);

    // How long to watch for a rebuild which should not happen.
    private static readonly TimeSpan QuietPeriod = TimeSpan.FromSeconds(1);

    private TestSite _site = null!;
    private WatchRun? _run;

    [SetUp]
    public void SetUp()
    {
        _site = new TestSite();
        _site.Write("components/header.html", "<h1>old header</h1>\n");
        _site.Write("scaffold/index.html", "{{{ header.html }}}\n<p>{{ version }}</p>\n");
        _site.Write("scaffold/about.html", "about\n");
        _site.WriteConfig("""{"version": "1.0"}""");
    }

    [TearDown]
    public void TearDown()
    {
        try
        {
            _run?.Dispose();
            _run = null;
        }
        finally
        {
            _site.Dispose();
        }
    }

    [Test]
    public void InitialBuildRunsAtStartup()
    {
        var run = Start();

        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<h1>old header</h1>\n<p>1.0</p>\n"));
        Assert.That(run.Rebuilds, Is.Zero);
    }

    [Test]
    public void ModifyingAPageRebuilds()
    {
        var run = Start();

        AssertRebuilds(run, () => _site.Write("scaffold/about.html", "new about\n"));

        Assert.That(_site.ReadOutput("about.html"), Is.EqualTo("new about\n"));
    }

    [Test]
    public void ModifyingAComponentRebuilds()
    {
        var run = Start();

        AssertRebuilds(run, () => _site.Write("components/header.html", "<h1>new header</h1>\n"));

        Assert.That(_site.ReadOutput("index.html"), Does.StartWith("<h1>new header</h1>\n"));
    }

    [Test]
    public void EditingTheConfigRebuilds()
    {
        var run = Start();

        AssertRebuilds(run, () => _site.WriteConfig("""{"version": "2.0"}"""));

        Assert.That(_site.ReadOutput("index.html"), Does.Contain("<p>2.0</p>"));
    }

    [Test]
    public void CreatingAPageRebuilds()
    {
        var run = Start();

        AssertRebuilds(run, () => _site.Write("scaffold/blog/first.html", "first\n"));

        Assert.That(_site.ReadOutput("blog/first.html"), Is.EqualTo("first\n"));
    }

    [Test]
    public void DeletingAPageRebuilds()
    {
        var run = Start();
        Assert.That(_site.OutputPath("about.html"), Does.Exist);

        AssertRebuilds(run, () => File.Delete(InputPath("scaffold/about.html")));

        Assert.That(_site.OutputPath("about.html"), Does.Not.Exist);
        Assert.That(_site.OutputPath("index.html"), Does.Exist);
    }

    [Test]
    public void RenamingAPageRebuilds()
    {
        var run = Start();
        Assert.That(_site.OutputPath("about.html"), Does.Exist);

        AssertRebuilds(run, () => File.Move(InputPath("scaffold/about.html"), InputPath("scaffold/info.html")));

        Assert.That(_site.OutputPath("about.html"), Does.Not.Exist);
        Assert.That(_site.ReadOutput("info.html"), Is.EqualTo("about\n"));
    }

    [Test]
    public void AnEditWhichKeepsTheSizeRebuilds()
    {
        var run = Start();

        AssertRebuilds(run, () => _site.Write("scaffold/about.html", "ABOUT\n"));

        Assert.That(_site.ReadOutput("about.html"), Is.EqualTo("ABOUT\n"));
    }

    [Test]
    public void AnAtomicSaveRebuilds()
    {
        var run = Start();

        AssertRebuilds(run, () =>
        {
            _site.Write("scaffold/about.html.tmp", "saved\n");
            File.Move(InputPath("scaffold/about.html.tmp"), InputPath("scaffold/about.html"), overwrite: true);
        });

        Assert.That(_site.ReadOutput("about.html"), Is.EqualTo("saved\n"));
        Assert.That(_site.OutputPath("about.html.tmp"), Does.Not.Exist);
    }

    [Test]
    public void AnEditMadeDuringARebuildIsInTheFinalOutput()
    {
        var run = Start();
        var edited = false;

        // Pages are built in name order, so about.html has been read by the time index.html is logged.
        run.OnLog = line =>
        {
            if (!edited && line.EndsWith("index.html", StringComparison.Ordinal))
            {
                edited = true;
                _site.Write("scaffold/about.html", "second\n");
            }
        };

        _site.Write("scaffold/about.html", "first\n");
        var elapsed = WaitFor(() => run.Completions == 3, "both rebuilds");

        Assert.That(elapsed, Is.LessThan(RebuildLimit));
        Assert.That(_site.ReadOutput("about.html"), Is.EqualTo("second\n"));
    }

    [Test]
    public void ABurstOfWritesRebuildsOnce()
    {
        var run = Start();

        for (var write = 1; write <= 5; write++)
        {
            _site.Write("scaffold/about.html", $"write {write}\n");
            if (write < 5)
            {
                Thread.Sleep(20);
            }
        }

        WaitFor(() => run.Completions == 2, "the rebuild");
        Thread.Sleep(QuietPeriod);

        Assert.That(run.Rebuilds, Is.EqualTo(1));
        Assert.That(_site.ReadOutput("about.html"), Is.EqualTo("write 5\n"));
    }

    [TestCase("output")]
    [TestCase("dist/site")]
    public void AnOutputFolderInsideTheInputDoesNotTriggerRebuilds(string relativeOutput)
    {
        var output = InputPath(relativeOutput);
        var run = Start(output);

        Thread.Sleep(QuietPeriod);
        Assert.That(run.Rebuilds, Is.Zero);

        File.WriteAllText(Path.Combine(output, "extra.html"), "written by hand\n");
        Thread.Sleep(QuietPeriod);
        Assert.That(run.Rebuilds, Is.Zero);

        // The rest of the input is still watched, and the rebuild does not set off another.
        AssertRebuilds(run, () => _site.Write("scaffold/about.html", "new about\n"));
        Thread.Sleep(QuietPeriod);
        Assert.That(run.Rebuilds, Is.EqualTo(1));
        Assert.That(File.ReadAllText(Path.Combine(output, "about.html")), Is.EqualTo("new about\n"));
    }

    [Test]
    public void AFailedBuildIsReportedAndTheNextChangeRebuilds()
    {
        var run = Start();

        _site.Write("scaffold/about.html", "{{ missing }}\n");
        var elapsed = WaitFor(() => run.Errors.Contains("Unknown variable 'missing'"), "the error");
        Assert.That(elapsed, Is.LessThan(RebuildLimit));
        Assert.That(run.IsRunning, Is.True);
        Assert.That(run.Completions, Is.EqualTo(1));

        AssertRebuilds(run, () => _site.Write("scaffold/about.html", "fixed {{ version }}\n"));
        Assert.That(_site.ReadOutput("about.html"), Is.EqualTo("fixed 1.0\n"));
    }

    [Test]
    public void AFailedInitialBuildKeepsWatching()
    {
        _site.Write("scaffold/about.html", "{{ missing }}\n");
        var run = StartWithoutWaiting(_site.OutputFolder);
        WaitFor(() => run.Errors.Contains("Unknown variable 'missing'"), "the error");
        LetTheStartupCheckPass(run);

        _site.Write("scaffold/about.html", "fixed\n");
        var elapsed = WaitFor(() => run.Completions == 1, "the rebuild");

        Assert.That(elapsed, Is.LessThan(RebuildLimit));
        Assert.That(_site.ReadOutput("about.html"), Is.EqualTo("fixed\n"));
    }

    [Test]
    public void CancellingReturnsZero()
    {
        var run = Start();

        var clock = Stopwatch.StartNew();
        var exitCode = run.Stop();

        Assert.That(exitCode, Is.Zero);
        Assert.That(clock.Elapsed, Is.LessThan(RebuildLimit));
    }

    [Test]
    [Platform(Exclude = "Win")]
    public void SigintStopsTheWatchingProcessWithExitCodeZero()
    {
        var start = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var argument in new[]
        {
            Path.Combine(TestContext.CurrentContext.TestDirectory, "Scaffss.dll"),
            "-i", _site.InputFolder, "-o", _site.OutputFolder, "--watch",
        })
        {
            start.ArgumentList.Add(argument);
        }

        using var process = new Process { StartInfo = start };
        var built = new ManualResetEventSlim();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data == "Construction complete")
            {
                built.Set();
            }
        };
        process.ErrorDataReceived += (_, _) => { };

        process.Start();
        try
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();
            Assert.That(built.Wait(TimeSpan.FromSeconds(30)), Is.True, "the initial build");

            using (var kill = Process.Start("kill", ["-INT", $"{process.Id}"]))
            {
                kill.WaitForExit();
            }

            Assert.That(process.WaitForExit(PollLimit), Is.True, "exit after SIGINT");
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

    private string InputPath(string relativePath) => Path.Combine(_site.InputFolder, relativePath);

    // Starts watching and waits for the initial build.
    private WatchRun Start(string? outputFolder = null)
    {
        var run = StartWithoutWaiting(outputFolder ?? _site.OutputFolder);
        WaitFor(() => run.Completions == 1, "the initial build");
        LetTheStartupCheckPass(run);
        return run;
    }

    // Just after the initial build the watcher compares the input folder once without waiting for an event. A change
    // made before then would be picked up even if no events arrived, so tests must not make one until it has run.
    private static void LetTheStartupCheckPass(WatchRun run)
    {
        Thread.Sleep(QuietPeriod);
        Assert.That(run.Rebuilds, Is.Zero);
    }

    private WatchRun StartWithoutWaiting(string outputFolder) =>
        _run = new WatchRun(new BuildOptions(_site.InputFolder, outputFolder, Watch: true));

    private static void AssertRebuilds(WatchRun run, Action change)
    {
        var completions = run.Completions;

        change();
        var elapsed = WaitFor(() => run.Completions > completions, "the rebuild");

        Assert.That(elapsed, Is.LessThan(RebuildLimit));
    }

    private static TimeSpan WaitFor(Func<bool> condition, string what)
    {
        var clock = Stopwatch.StartNew();
        while (!condition())
        {
            Assert.That(clock.Elapsed, Is.LessThan(PollLimit), $"timed out waiting for {what}");
            Thread.Sleep(10);
        }

        return clock.Elapsed;
    }

    /// <summary>A watcher running in the background until stopped or disposed.</summary>
    private sealed class WatchRun : IDisposable
    {
        private readonly CancellationTokenSource _cancellation = new();
        private readonly HookedWriter _stdoutText = new();
        private readonly StringWriter _stderrText = new();
        private readonly TextWriter _stdout;
        private readonly TextWriter _stderr;
        private readonly Task<int> _task;

        public WatchRun(BuildOptions options)
        {
            _stdout = TextWriter.Synchronized(_stdoutText);
            _stderr = TextWriter.Synchronized(_stderrText);
            var token = _cancellation.Token;
            _task = Task.Factory.StartNew(
                () => Watcher.Run(options, _stdout, _stderr, token, Debounce),
                CancellationToken.None,
                TaskCreationOptions.LongRunning,
                TaskScheduler.Default);
        }

        public bool IsRunning => !_task.IsCompleted;

        /// <summary>Called on the watcher's thread with each line it logs, part way through a build.</summary>
        public Action<string>? OnLog
        {
            set => _stdoutText.OnLine = value;
        }

        /// <summary>The number of rebuilds started.</summary>
        public int Rebuilds => Regex.Matches(Read(_stdout, _stdoutText), "^Rebuild #", RegexOptions.Multiline).Count;

        /// <summary>The number of successful builds, including the initial one.</summary>
        public int Completions => Regex.Matches(Read(_stdout, _stdoutText), "^Construction complete", RegexOptions.Multiline).Count;

        public string Errors => Read(_stderr, _stderrText);

        public int Stop()
        {
            _cancellation.Cancel();
            Assert.That(_task.Wait(PollLimit), Is.True, "the watcher did not stop");
            return _task.Result;
        }

        public void Dispose()
        {
            Stop();
            _cancellation.Dispose();
        }

        private sealed class HookedWriter : StringWriter
        {
            public volatile Action<string>? OnLine;

            public override void WriteLine(string? value)
            {
                base.WriteLine(value);
                OnLine?.Invoke(value ?? "");
            }
        }

        // The synchronized wrapper doesn't pass ToString() on, so the text is read under the lock its writes take.
        private static string Read(TextWriter writer, StringWriter text)
        {
            lock (writer)
            {
                return text.ToString();
            }
        }
    }
}
