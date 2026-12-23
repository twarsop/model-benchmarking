using System.Diagnostics;
using System.IO.Enumeration;

namespace Scaffss;

/// <summary>Builds a site, then rebuilds it whenever its input folder changes.</summary>
public static class Watcher
{
    private const int Success = 0;
    private const int WatchFailed = 1;
    private const int MaxSymlinks = 40;

    private static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(200);
    private static readonly TimeSpan MinimumMaxWait = TimeSpan.FromSeconds(1);

    /// <inheritdoc cref="Run(BuildOptions, TextWriter, TextWriter, TimeSpan, CancellationToken)"/>
    public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token) =>
        Run(options, stdout, stderr, DefaultDebounce, token);

    /// <summary>
    /// Builds once, then again each time the input folder changes and stays quiet for <paramref name="debounce"/>,
    /// or has been changing for a second or so without a break. Failed builds are reported and don't stop it.
    /// </summary>
    /// <returns>The exit code: 0 once cancelled, or 1 if the input folder can't be watched.</returns>
    public static int Run(
        BuildOptions options, TextWriter stdout, TextWriter stderr, TimeSpan debounce, CancellationToken token)
    {
        if (!Directory.Exists(options.InputFolder))
        {
            stderr.WriteLine(MissingInputFolder(options));
            return WatchFailed;
        }

        // Never disposed, because a late event can still set it after the FileSystemWatcher is disposed.
        var changed = new ManualResetEventSlim();
        try
        {
            var inputFolder = ResolveLinks(options.InputFolder);
            var outputFolder = ResolveLinks(options.OutputFolder);

            // Started before the first build, so that a change made during it isn't missed.
            using var watcher = StartWatching(inputFolder, outputFolder, changed);
            BuildOnChange(options, inputFolder, outputFolder, changed, stdout, stderr, debounce, token);
            return Success;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return Success;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine($"Can't watch {options.InputFolder}: {exception.Message}");
            return WatchFailed;
        }
    }

    /// <summary>
    /// Runs every build on the calling thread, so they never overlap. Events only prompt a look at the input folder:
    /// it's rebuilt if it differs from what the last build started with. That ignores events reported late, for changes
    /// already built, and turns any number of changes during a build into one more build. As events can also arrive after
    /// a burst of changes has begun, a difference is built only once two looks, a quiet debounce apart, are the same,
    /// or once it has waited so long that the changes may never stop.
    /// </summary>
    private static void BuildOnChange(
        BuildOptions options,
        string inputFolder,
        string outputFolder,
        ManualResetEventSlim changed,
        TextWriter stdout,
        TextWriter stderr,
        TimeSpan debounce,
        CancellationToken token)
    {
        // Settling takes two debounces after the last change, so leave at least as long again for a burst to finish.
        var maxWait = debounce * 4 > MinimumMaxWait ? debounce * 4 : MinimumMaxWait;

        var built = Snapshot(inputFolder, outputFolder);
        Build(options, stdout, stderr);

        // Differs from what was built, but may still be changing.
        HashSet<(string Path, DateTimeOffset Modified, long Length)>? pending = null;

        // When the first change that may not have been built was noticed.
        long? waitingSince = null;

        for (var rebuilds = 0; ;)
        {
            while (changed.Wait(debounce, token))
            {
                changed.Reset();
                waitingSince ??= Stopwatch.GetTimestamp();
                if (Stopwatch.GetElapsedTime(waitingSince.Value) >= maxWait)
                {
                    break;
                }
            }

            var current = Snapshot(inputFolder, outputFolder);
            if (current.SetEquals(built))
            {
                pending = null;
                waitingSince = null;
                changed.Wait(token);
                continue;
            }

            waitingSince ??= Stopwatch.GetTimestamp();
            var settled = pending is not null && current.SetEquals(pending);
            if (!settled && Stopwatch.GetElapsedTime(waitingSince.Value) < maxWait)
            {
                pending = current;
                continue;
            }

            built = current;
            pending = null;
            waitingSince = null;
            stdout.WriteLine($"Rebuild #{++rebuilds}");
            Build(options, stdout, stderr);
        }
    }

    private static void Build(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            // SiteBuilder would build an empty site, wiping the last good one.
            if (!Directory.Exists(options.InputFolder))
            {
                throw new BuildException(MissingInputFolder(options));
            }

            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
        }
        catch (Exception exception) when (exception is BuildException or IOException)
        {
            stderr.WriteLine(exception.Message);
        }
    }

    private static string MissingInputFolder(BuildOptions options) =>
        $"Input folder {options.InputFolder} doesn't exist or isn't a folder";

    private static FileSystemWatcher StartWatching(
        string inputFolder, string outputFolder, ManualResetEventSlim changed)
    {
        var watcher = new FileSystemWatcher(inputFolder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                | NotifyFilters.Size | NotifyFilters.CreationTime,
        };

        watcher.Created += OnChange;
        watcher.Changed += OnChange;
        watcher.Deleted += OnChange;
        watcher.Renamed += (_, e) =>
        {
            if (!IsWithin(outputFolder, e.OldFullPath) || !IsWithin(outputFolder, e.FullPath))
            {
                changed.Set();
            }
        };

        // Events were lost, so look for changes. Rebuilding regardless could loop forever when the output folder is
        // inside the input folder, as a build's own writes can be what overflowed the buffer.
        watcher.Error += (_, _) => changed.Set();

        try
        {
            watcher.EnableRaisingEvents = true;
            return watcher;
        }
        catch
        {
            watcher.Dispose();
            throw;
        }

        void OnChange(object sender, FileSystemEventArgs e)
        {
            if (!IsWithin(outputFolder, e.FullPath))
            {
                changed.Set();
            }
        }
    }

    /// <summary>
    /// Everything in the input folder except the output folder. Folders have no time, as writing the output can change
    /// their parent's. Symlinked folders aren't followed, as in <see cref="SiteBuilder"/>.
    /// </summary>
    private static HashSet<(string Path, DateTimeOffset Modified, long Length)> Snapshot(
        string inputFolder, string outputFolder)
    {
        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 };
        try
        {
            return new FileSystemEnumerable<(string, DateTimeOffset, long)>(
                inputFolder,
                (ref FileSystemEntry entry) => entry.IsDirectory
                    ? (entry.ToFullPath(), default, -1)
                    : (entry.ToFullPath(), entry.LastWriteTimeUtc, entry.Length),
                options)
            {
                ShouldIncludePredicate = (ref FileSystemEntry entry) => !IsWithin(outputFolder, entry.ToFullPath()),
                ShouldRecursePredicate = (ref FileSystemEntry entry) =>
                    !entry.Attributes.HasFlag(FileAttributes.ReparsePoint)
                    && !IsWithin(outputFolder, entry.ToFullPath()),
            }.ToHashSet();
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // The input folder has gone or can't be read, which the build reports.
            return [];
        }
    }

    /// <summary>Whether the path is the folder or below it, ignoring case where the platform usually does.</summary>
    private static bool IsWithin(string folder, string path)
    {
        var relativePath = Path.GetRelativePath(folder, path);
        return relativePath != ".."
            && !relativePath.StartsWith($"..{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
            && !Path.IsPathRooted(relativePath);
    }

    /// <summary>
    /// The full path with every symlink in it resolved, such as macOS's /var, so that paths to the same place compare
    /// equal. Parts that don't exist yet are kept.
    /// </summary>
    private static string ResolveLinks(string path, int depth = 0)
    {
        if (depth > MaxSymlinks)
        {
            throw new IOException($"Too many levels of symbolic links in {path}");
        }

        var fullPath = Path.GetFullPath(path);
        var resolved = Path.GetPathRoot(fullPath)!;
        foreach (var name in fullPath[resolved.Length..].Split(
            Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var target = new DirectoryInfo(Path.Combine(resolved, name)).LinkTarget;
            resolved = target is null
                ? Path.Combine(resolved, name)
                : ResolveLinks(Path.Combine(resolved, target), depth + 1);
        }

        return resolved;
    }
}
