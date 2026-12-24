using System.Diagnostics;

namespace Scaffss.Tests;

/// <summary>Tests for <see cref="Watcher"/>.</summary>
[TestFixture]
public class WatchTests
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan PollTimeout = TimeSpan.FromSeconds(5);

    private TestSite _site = null!;
    private WatchRun? _run;

    [TearDown]
    public void StopAndDispose()
    {
        _run?.Dispose();
        _run = null;
        _site?.Dispose();
    }

    private WatchRun Start(TestSite site)
    {
        _site = site;
        _run = new WatchRun(site, Debounce);
        return _run;
    }

    private static TestSite NewSite(bool outputInsideInput = false)
    {
        var site = new TestSite(outputInsideInput);
        site.Write("scaffold/index.html", "<p>one</p>\n");
        return site;
    }

    [Test]
    public void InitialBuildRunsAtStartupBeforeAnyChange()
    {
        var run = Start(NewSite());

        Assert.That(run.WaitForInitialBuild(), Is.True, "initial build did not complete");
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>one</p>\n"));
        Assert.That(run.RebuildCount, Is.EqualTo(0));
    }

    [Test]
    public void ModifyingAScaffoldPageRebuilds()
    {
        var run = StartAndSettle(NewSite());

        var elapsed = run.TimeUntil(() => _site.Write("scaffold/index.html", "<p>two</p>\n"), () => OutputIs("index.html", "<p>two</p>\n"));

        Assert.That(elapsed, Is.Not.Null.And.LessThan(TimeSpan.FromSeconds(2)));
        Assert.That(run.RebuildCount, Is.GreaterThanOrEqualTo(1));
    }

    [Test]
    public void ModifyingAComponentRebuilds()
    {
        _site = NewSite();
        _site.Write("components/box.html", "<b>old</b>\n");
        _site.Write("scaffold/index.html", "{{{ box.html }}}\n");
        var run = StartAndSettle(_site);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<b>old</b>\n"));

        var elapsed = run.TimeUntil(() => _site.Write("components/box.html", "<b>new</b>\n"), () => OutputIs("index.html", "<b>new</b>\n"));

        Assert.That(elapsed, Is.Not.Null.And.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public void EditingConfigJsonRebuilds()
    {
        _site = NewSite();
        _site.WriteConfig("""{"name": "alpha"}""");
        _site.Write("scaffold/index.html", "<p>{{ name }}</p>\n");
        var run = StartAndSettle(_site);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>alpha</p>\n"));

        var elapsed = run.TimeUntil(() => _site.WriteConfig("""{"name": "beta"}"""), () => OutputIs("index.html", "<p>beta</p>\n"));

        Assert.That(elapsed, Is.Not.Null.And.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public void CreatingAPageRebuilds()
    {
        var run = StartAndSettle(NewSite());

        var elapsed = run.TimeUntil(() => _site.Write("scaffold/new.html", "<p>new</p>\n"), () => OutputIs("new.html", "<p>new</p>\n"));

        Assert.That(elapsed, Is.Not.Null.And.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public void DeletingAPageRebuilds()
    {
        _site = NewSite();
        _site.Write("scaffold/gone.html", "<p>gone</p>\n");
        var run = StartAndSettle(_site);
        Assert.That(_site.OutputFileExists("gone.html"), Is.True);

        var elapsed = run.TimeUntil(
            () => File.Delete(Path.Combine(_site.InputFolder, "scaffold", "gone.html")),
            () => !_site.OutputFileExists("gone.html"));

        Assert.That(elapsed, Is.Not.Null.And.LessThan(TimeSpan.FromSeconds(2)));
        Assert.That(_site.OutputFileExists("index.html"), Is.True);
    }

    [Test]
    public void RenamingAPageRebuilds()
    {
        _site = NewSite();
        _site.Write("scaffold/before.html", "<p>moved</p>\n");
        var run = StartAndSettle(_site);

        var elapsed = run.TimeUntil(
            () => File.Move(
                Path.Combine(_site.InputFolder, "scaffold", "before.html"),
                Path.Combine(_site.InputFolder, "scaffold", "after.html")),
            () => OutputIs("after.html", "<p>moved</p>\n") && !_site.OutputFileExists("before.html"));

        Assert.That(elapsed, Is.Not.Null.And.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public void RapidWritesAreCollapsedIntoOneRebuild()
    {
        var run = StartAndSettle(NewSite());

        for (var i = 1; i <= 5; i++)
        {
            _site.Write("scaffold/index.html", $"<p>v{i}</p>\n");
            Thread.Sleep(20);
        }

        Assert.That(Poll(() => OutputIs("index.html", "<p>v5</p>\n")), Is.True, "final content never built");
        Assert.That(Poll(() => run.RebuildCount >= 1), Is.True);
        Thread.Sleep(1000);

        Assert.That(run.RebuildCount, Is.EqualTo(1), run.Stdout);
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>v5</p>\n"));
    }

    [Test]
    public void OutputInsideInputDoesNotTriggerRebuilds()
    {
        var run = StartAndSettle(NewSite(outputInsideInput: true));
        Assert.That(_site.ReadOutput("index.html"), Is.EqualTo("<p>one</p>\n"));

        Thread.Sleep(1000);
        Assert.That(run.RebuildCount, Is.EqualTo(0), "the build's own writes triggered a rebuild\n" + run.Stdout);

        _site.WriteOutput("stray.html", "stray");
        _site.CreateOutputDirectory("sub");
        _site.WriteOutput("sub/more.html", "more");
        Thread.Sleep(1000);
        Assert.That(run.RebuildCount, Is.EqualTo(0), "a write into the output folder triggered a rebuild\n" + run.Stdout);

        // The watcher is still alive: a real change is picked up.
        _site.Write("scaffold/index.html", "<p>two</p>\n");
        Assert.That(Poll(() => OutputIs("index.html", "<p>two</p>\n")), Is.True);
        Assert.That(run.RebuildCount, Is.EqualTo(1));
    }

    [Test]
    public void UnknownVariableReportsErrorKeepsWatchingAndRecovers()
    {
        _site = NewSite();
        _site.WriteConfig("""{"name": "ok"}""");
        _site.Write("scaffold/index.html", "<p>{{ name }}</p>\n");
        var run = StartAndSettle(_site);

        _site.Write("scaffold/index.html", "<p>{{ nme }}</p>\n");
        Assert.That(Poll(() => run.Stderr.Contains("nme", StringComparison.Ordinal)), Is.True, "error was not reported on stderr");
        Assert.That(run.IsRunning, Is.True, "Run exited after a failed build");

        _site.Write("scaffold/index.html", "<p>{{ name }}</p>\n");
        Assert.That(Poll(() => OutputIs("index.html", "<p>ok</p>\n")), Is.True, "fixing the error did not rebuild");
        Assert.That(run.IsRunning, Is.True);
    }

    [Test]
    public void FailingInitialBuildKeepsWatching()
    {
        _site = NewSite();
        _site.Write("scaffold/index.html", "<p>{{ missing }}</p>\n");
        var run = Start(_site);
        Assert.That(Poll(() => run.Stderr.Contains("missing", StringComparison.Ordinal)), Is.True);
        Assert.That(run.IsRunning, Is.True);
        run.Settle();

        _site.Write("scaffold/index.html", "<p>fixed</p>\n");
        Assert.That(Poll(() => OutputIs("index.html", "<p>fixed</p>\n")), Is.True);
    }

    [Test]
    public void CancellingTheTokenReturnsZeroPromptly()
    {
        var run = StartAndSettle(NewSite());

        var stopwatch = Stopwatch.StartNew();
        var exitCode = run.Cancel();
        stopwatch.Stop();

        Assert.That(exitCode, Is.EqualTo(0));
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    public void CancellingMidDebounceReturnsZeroPromptly()
    {
        _site = NewSite();
        _run = new WatchRun(_site, TimeSpan.FromSeconds(30));
        var run = _run;
        Assert.That(run.WaitForInitialBuild(), Is.True);

        _site.Write("scaffold/index.html", "<p>two</p>\n");
        Thread.Sleep(300);
        var stopwatch = Stopwatch.StartNew();
        var exitCode = run.Cancel();
        stopwatch.Stop();

        Assert.That(exitCode, Is.EqualTo(0));
        Assert.That(stopwatch.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    [Platform(Exclude = "Win")]
    public void CtrlCStopsTheWatchSubprocessWithExitCodeZero()
    {
        _site = NewSite();
        var dll = Path.Combine(TestContext.CurrentContext.TestDirectory, "Scaffss.dll");
        Assert.That(File.Exists(dll), Is.True, dll);

        var info = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        info.ArgumentList.Add(dll);
        info.ArgumentList.Add("-i");
        info.ArgumentList.Add(_site.InputFolder);
        info.ArgumentList.Add("-o");
        info.ArgumentList.Add(_site.OutputFolder);
        info.ArgumentList.Add("--watch");

        using var process = new Process { StartInfo = info };
        var built = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var stdout = new System.Text.StringBuilder();
        var stderr = new System.Text.StringBuilder();
        process.OutputDataReceived += (_, e) =>
        {
            if (e.Data == null)
            {
                return;
            }

            lock (stdout)
            {
                stdout.AppendLine(e.Data);
            }

            if (e.Data.Contains("Construction complete", StringComparison.Ordinal))
            {
                built.TrySetResult();
            }
        };
        process.ErrorDataReceived += (_, e) =>
        {
            if (e.Data != null)
            {
                lock (stderr)
                {
                    stderr.AppendLine(e.Data);
                }
            }
        };

        process.Start();
        try
        {
            process.BeginOutputReadLine();
            process.BeginErrorReadLine();

            Assert.That(built.Task.Wait(TimeSpan.FromSeconds(30)), Is.True, "no 'Construction complete' from the subprocess");
            Thread.Sleep(300);

            using (var kill = Process.Start(new ProcessStartInfo("/bin/kill") { ArgumentList = { "-INT", process.Id.ToString() }, UseShellExecute = false })!)
            {
                kill.WaitForExit();
                Assert.That(kill.ExitCode, Is.EqualTo(0));
            }

            Assert.That(process.WaitForExit(TimeSpan.FromSeconds(5)), Is.True, "the process did not exit after SIGINT");
            process.WaitForExit();
            Assert.That(process.ExitCode, Is.EqualTo(0), "stderr: " + stderr);
        }
        finally
        {
            if (!process.HasExited)
            {
                process.Kill(entireProcessTree: true);
            }
        }
    }

    private WatchRun StartAndSettle(TestSite site)
    {
        var run = Start(site);
        Assert.That(run.WaitForInitialBuild(), Is.True, "initial build did not complete");
        run.Settle();
        return run;
    }

    private bool OutputIs(string relativePath, string expected)
    {
        try
        {
            return _site.ReadOutput(relativePath) == expected;
        }
        catch (IOException)
        {
            return false;
        }
        catch (UnauthorizedAccessException)
        {
            return false;
        }
    }

    private static bool Poll(Func<bool> condition) => WatchRun.PollUntil(condition, PollTimeout) != null;

    /// <summary>Runs <see cref="Watcher.Run"/> on a background task with captured output.</summary>
    private sealed class WatchRun : IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly StringWriter _stdoutBuffer = new();
        private readonly StringWriter _stderrBuffer = new();
        private readonly TextWriter _stdout;
        private readonly TextWriter _stderr;
        private readonly Task<int> _task;

        public WatchRun(TestSite site, TimeSpan debounce)
        {
            _stdout = TextWriter.Synchronized(_stdoutBuffer);
            _stderr = TextWriter.Synchronized(_stderrBuffer);
            var options = new BuildOptions(site.InputFolder, site.OutputFolder, Watch: true);
            _task = Task.Factory.StartNew(
                () => Watcher.Run(options, _stdout, _stderr, _cts.Token, debounce),
                TaskCreationOptions.LongRunning);
        }

        // A synchronized writer locks on itself, so take the same lock to read the underlying buffer.
        public string Stdout
        {
            get
            {
                lock (_stdout)
                {
                    return _stdoutBuffer.ToString();
                }
            }
        }

        public string Stderr
        {
            get
            {
                lock (_stderr)
                {
                    return _stderrBuffer.ToString();
                }
            }
        }

        public bool IsRunning => !_task.IsCompleted;

        public int RebuildCount => Stdout.Split('\n').Count(line => line.StartsWith("Rebuild #", StringComparison.Ordinal));

        public bool WaitForInitialBuild() =>
            PollUntil(() => Stdout.Contains("Construction complete", StringComparison.Ordinal), PollTimeout) != null;

        /// <summary>
        /// Gives file system events from the test's own setup writes (which some platforms deliver late) time to
        /// arrive, and waits out any rebuild they caused, so later assertions see a quiet baseline.
        /// </summary>
        public void Settle()
        {
            Thread.Sleep(400);
            var last = -1;
            while (last != RebuildCount)
            {
                last = RebuildCount;
                Thread.Sleep(300);
            }
        }

        /// <summary>Runs <paramref name="action"/> and returns how long until <paramref name="condition"/> held (null if never).</summary>
        public TimeSpan? TimeUntil(Action action, Func<bool> condition)
        {
            var stopwatch = Stopwatch.StartNew();
            action();
            return PollUntil(condition, PollTimeout) is null ? null : stopwatch.Elapsed;
        }

        public static TimeSpan? PollUntil(Func<bool> condition, TimeSpan timeout)
        {
            var stopwatch = Stopwatch.StartNew();
            while (stopwatch.Elapsed < timeout)
            {
                if (condition())
                {
                    return stopwatch.Elapsed;
                }

                Thread.Sleep(10);
            }

            return condition() ? stopwatch.Elapsed : null;
        }

        public int Cancel()
        {
            _cts.Cancel();
            Assert.That(_task.Wait(PollTimeout), Is.True, "Run did not return after cancellation");
            return _task.Result;
        }

        public void Dispose()
        {
            _cts.Cancel();
            _task.Wait(PollTimeout);
            _cts.Dispose();
        }
    }
}
