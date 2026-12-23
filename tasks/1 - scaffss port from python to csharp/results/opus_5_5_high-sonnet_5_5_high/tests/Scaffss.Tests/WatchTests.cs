using System.Diagnostics;

namespace Scaffss.Tests;

[TestFixture]
public class WatchTests
{
    private static readonly TimeSpan Debounce = TimeSpan.FromMilliseconds(50);
    private static readonly TimeSpan PollLimit = TimeSpan.FromSeconds(5);

    private sealed class Session : IDisposable
    {
        private readonly CancellationTokenSource _cts = new();
        private readonly Task<int> _task;
        private readonly StringWriter _out;
        private readonly StringWriter _err;

        public Session(TestSite site, string? output = null)
        {
            Site = site;
            _out = new StringWriter();
            _err = new StringWriter();
            Stdout = TextWriter.Synchronized(_out);
            Stderr = TextWriter.Synchronized(_err);
            var options = new BuildOptions(site.Input, output ?? site.Output, true);
            _task = Task.Run(() => Watcher.Run(options, Stdout, Stderr, _cts.Token, Debounce));
        }

        public TestSite Site { get; }
        public TextWriter Stdout { get; }
        public TextWriter Stderr { get; }
        public string Out => Snapshot(Stdout, _out);
        public string Err => Snapshot(Stderr, _err);
        public int Rebuilds => Out.Split('\n').Count(l => l.TrimEnd('\r').StartsWith("Rebuild #", StringComparison.Ordinal));
        public int Completions => Out.Split('\n').Count(l => l.TrimEnd('\r') == "Construction complete");

        private static string Snapshot(TextWriter sync, StringWriter w)
        {
            lock (sync)
            {
                return w.ToString();
            }
        }

        public void WaitForInitial() => Assert.That(WaitFor(() => Completions >= 1 || Err.Length > 0), "initial build did not finish");

        public int Stop()
        {
            _cts.Cancel();
            Assert.That(_task.Wait(TimeSpan.FromSeconds(2)), "Run did not return after cancel");
            return _task.Result;
        }

        public void Dispose()
        {
            _cts.Cancel();
            try
            {
                _task.Wait(TimeSpan.FromSeconds(5));
            }
            catch (AggregateException)
            {
            }

            _cts.Dispose();
        }
    }

    private static bool WaitFor(Func<bool> condition, TimeSpan? limit = null)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < (limit ?? PollLimit))
        {
            try
            {
                if (condition())
                {
                    return true;
                }
            }
            catch (IOException)
            {
            }

            Thread.Sleep(10);
        }

        return false;
    }

    private static void AssertRebuiltWithin2s(Func<bool> condition, string what)
    {
        var sw = Stopwatch.StartNew();
        Assert.That(WaitFor(condition), what);
        Assert.That(sw.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)), what);
    }

    private static TestSite NewSite()
    {
        var site = new TestSite();
        site.Write("scaffold/index.html", "<p>v1</p>\n");
        site.Write("components/c.html", "<b>c1</b>\n");
        site.Write("scaffold/comp.html", "{{{ c.html }}}\n");
        site.WriteConfig("{\"name\": \"n1\"}");
        site.Write("scaffold/var.html", "{{ name }}\n");
        return site;
    }

    [Test]
    public void MissingInputFolderReturnsOneWithMessage()
    {
        var missing = Path.Combine(Path.GetTempPath(), "scaffss-missing-" + Guid.NewGuid().ToString("N"));
        var stdout = new StringWriter();
        var stderr = new StringWriter();
        var sw = Stopwatch.StartNew();
        var code = Watcher.Run(new BuildOptions(missing, missing + "-out", true), stdout, stderr, CancellationToken.None);
        Assert.That(code, Is.EqualTo(1));
        Assert.That(sw.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
        Assert.That(stderr.ToString(), Does.Contain(missing));
    }

    [Test]
    public void InitialBuildRunsAtStartup()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        Assert.That(site.ReadOutput("index.html"), Is.EqualTo("<p>v1</p>\n"));
        Assert.That(s.Rebuilds, Is.EqualTo(0));
    }

    [Test]
    public void ModifyingPageRebuilds()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        site.Write("scaffold/index.html", "<p>v2</p>\n");
        AssertRebuiltWithin2s(() => site.ReadOutput("index.html") == "<p>v2</p>\n", "page rebuild");
        Assert.That(s.Out, Does.Contain("Rebuild #1"));
    }

    [Test]
    public void ModifyingComponentRebuilds()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        site.Write("components/c.html", "<b>c2</b>\n");
        AssertRebuiltWithin2s(() => site.ReadOutput("comp.html").Contains("c2"), "component rebuild");
    }

    [Test]
    public void EditingConfigRebuilds()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        site.WriteConfig("{\"name\": \"n2\"}");
        AssertRebuiltWithin2s(() => site.ReadOutput("var.html").Contains("n2"), "config rebuild");
    }

    [Test]
    public void CreatingPageRebuilds()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        site.Write("scaffold/new.html", "<p>new</p>\n");
        AssertRebuiltWithin2s(() => site.OutputExists("new.html"), "create rebuild");
    }

    [Test]
    public void DeletingPageRebuilds()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        Assert.That(site.OutputExists("index.html"));
        File.Delete(Path.Combine(site.Input, "scaffold/index.html"));
        AssertRebuiltWithin2s(() => !site.OutputExists("index.html"), "delete rebuild");
    }

    [Test]
    public void RenamingPageRebuilds()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        File.Move(Path.Combine(site.Input, "scaffold/index.html"), Path.Combine(site.Input, "scaffold/renamed.html"));
        AssertRebuiltWithin2s(() => site.OutputExists("renamed.html") && !site.OutputExists("index.html"), "rename rebuild");
    }

    [Test]
    public void BurstOfWritesCausesExactlyOneRebuild()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        for (var i = 0; i < 5; i++)
        {
            site.Write("scaffold/index.html", $"<p>burst{i}</p>\n");
            Thread.Sleep(20);
        }

        AssertRebuiltWithin2s(() => site.ReadOutput("index.html") == "<p>burst4</p>\n" && s.Rebuilds >= 1, "burst rebuild");
        Thread.Sleep(1000);
        Assert.That(s.Rebuilds, Is.EqualTo(1));
    }

    [Test]
    public void OutputInsideInputDoesNotTriggerRebuilds()
    {
        using var site = NewSite();
        var output = Path.Combine(site.Input, "dist");
        using var s = new Session(site, output);
        s.WaitForInitial();
        Thread.Sleep(1000);
        Assert.That(s.Rebuilds, Is.EqualTo(0));

        File.WriteAllText(Path.Combine(output, "stray.txt"), "x");
        Directory.CreateDirectory(Path.Combine(output, "sub"));
        File.WriteAllText(Path.Combine(output, "sub", "x.txt"), "x");
        Thread.Sleep(1000);
        Assert.That(s.Rebuilds, Is.EqualTo(0));

        // Watching still works for real input changes.
        site.Write("scaffold/index.html", "<p>v2</p>\n");
        AssertRebuiltWithin2s(() => File.ReadAllText(Path.Combine(output, "index.html")) == "<p>v2</p>\n", "input rebuild");
    }

    [Test]
    public void FailingBuildReportsErrorAndKeepsWatching()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        site.Write("scaffold/index.html", "{{ nope }}\n");
        Assert.That(WaitFor(() => s.Err.Contains("nope")), "error not written to stderr");

        site.Write("scaffold/index.html", "<p>fixed</p>\n");
        AssertRebuiltWithin2s(() => site.ReadOutput("index.html") == "<p>fixed</p>\n", "fix rebuild");
    }

    [Test]
    public void CancellingReturnsZero()
    {
        using var site = NewSite();
        using var s = new Session(site);
        s.WaitForInitial();
        var sw = Stopwatch.StartNew();
        Assert.That(s.Stop(), Is.EqualTo(0));
        Assert.That(sw.Elapsed, Is.LessThan(TimeSpan.FromSeconds(2)));
    }

    [Test]
    [Platform(Exclude = "Win")]
    public void SigintExitsWithZero()
    {
        using var site = NewSite();
        var dll = Path.Combine(TestContext.CurrentContext.TestDirectory, "Scaffss.dll");
        Assert.That(File.Exists(dll), "Scaffss.dll missing from test output");
        var psi = new ProcessStartInfo("dotnet")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false,
        };
        foreach (var a in new[] { dll, "-i", site.Input, "-o", site.Output, "--watch" })
        {
            psi.ArgumentList.Add(a);
        }

        using var p = Process.Start(psi)!;
        var ready = new ManualResetEventSlim(false);
        p.OutputDataReceived += (_, e) =>
        {
            if (e.Data != null && e.Data.Contains("Construction complete"))
            {
                ready.Set();
            }
        };
        p.ErrorDataReceived += (_, _) => { };
        p.BeginOutputReadLine();
        p.BeginErrorReadLine();
        try
        {
            Assert.That(ready.Wait(TimeSpan.FromSeconds(20)), "no initial build");
            // Give the watcher a moment to be armed after the first build.
            Thread.Sleep(300);
            using var kill = Process.Start(new ProcessStartInfo("kill") { ArgumentList = { "-INT", p.Id.ToString() }, UseShellExecute = false })!;
            kill.WaitForExit();
            Assert.That(p.WaitForExit(5000), "process did not exit after SIGINT");
            Assert.That(p.ExitCode, Is.EqualTo(0));
        }
        finally
        {
            if (!p.HasExited)
            {
                p.Kill(true);
            }
        }
    }
}
