using System.Diagnostics;

namespace Scaffss;

public static class Watcher
{
    private static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(200);

    /// <summary>How long after the first event a rebuild starts even though events are still arriving.</summary>
    private static readonly TimeSpan MaxWait = TimeSpan.FromSeconds(1);

    private static readonly TimeSpan RestartInterval = TimeSpan.FromSeconds(1);

    /// <summary>
    /// Builds the site, then rebuilds it whenever the input folder changes, until <paramref name="token"/> is
    /// cancelled. Build errors are written to <paramref name="stderr"/> and don't stop the watching.
    /// </summary>
    /// <returns>The exit code: 0 once cancelled, or 1 if the input folder can't be watched at all.</returns>
    public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token) =>
        Run(options, stdout, stderr, token, DefaultDebounce);

    /// <param name="debounce">How long the input folder must be quiet before a rebuild starts, up to a limit.</param>
    public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token, TimeSpan debounce)
    {
        if (!Directory.Exists(options.InputFolder))
        {
            stderr.WriteLine($"Can't watch {options.InputFolder}, it isn't a folder");
            return 1;
        }

        // Links are resolved so that the two folders, and the paths in events, can be compared with each other
        var inputFolder = ResolveLinks(options.InputFolder);
        var outputFolder = ResolveLinks(options.OutputFolder);

        // Never disposed, because an event handler can still be running after the FileSystemWatcher is disposed
        var changed = new AutoResetEvent(false);
        var watcherFailed = false;
        long firstEvent = 0; // The timestamp of the first event since the last look at the input folder, or 0

        void Signal()
        {
            Interlocked.CompareExchange(ref firstEvent, Stopwatch.GetTimestamp(), 0);
            changed.Set();
        }

        void OnChanged(object sender, FileSystemEventArgs e)
        {
            if (!IsInFolder(e.FullPath, outputFolder))
            {
                Signal();
            }
        }

        void OnRenamed(object sender, RenamedEventArgs e)
        {
            if (!IsInFolder(e.FullPath, outputFolder) || !IsInFolder(e.OldFullPath, outputFolder))
            {
                Signal();
            }
        }

        void OnError(object sender, ErrorEventArgs e)
        {
            Volatile.Write(ref watcherFailed, true);
            Signal();
        }

        using var watcher = new FileSystemWatcher(inputFolder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                | NotifyFilters.Size | NotifyFilters.CreationTime,
        };
        watcher.Created += OnChanged;
        watcher.Changed += OnChanged;
        watcher.Deleted += OnChanged;
        watcher.Renamed += OnRenamed;
        watcher.Error += OnError;

        if (!TryStart(watcher, out var error))
        {
            stderr.WriteLine($"Can't watch {options.InputFolder}: {error}");
            return 1;
        }

        // An event only prompts a look at the input folder. Whether to rebuild is decided by comparing it with how it
        // was just before the last build, because events can be late, repeated, or from before the watcher started.
        var built = TakeSnapshot(inputFolder, outputFolder);
        Build(options, stdout, stderr);

        // Look once without waiting for an event, in case the watcher missed a change while it was starting
        Signal();

        // All builds run on this thread, so they can't overlap. A change during a build leaves the event set.
        WaitHandle[] signals = [token.WaitHandle, changed];
        for (var rebuilds = 0; ;)
        {
            WaitHandle.WaitAny(signals);

            // It's 0 if the event came just before the last look reset it, so the wait starts now
            var first = Volatile.Read(ref firstEvent);
            WaitForQuiet(signals, debounce, first == 0 ? TimeSpan.Zero : Stopwatch.GetElapsedTime(first));

            if (token.IsCancellationRequested)
            {
                return 0;
            }

            if (Interlocked.Exchange(ref watcherFailed, false))
            {
                // Events may have been lost, but the comparison below still finds what they were for
                watcher.EnableRaisingEvents = false;
                if (!TryStart(watcher, out _))
                {
                    // Until it can be restarted, look for changes at intervals instead
                    token.WaitHandle.WaitOne(RestartInterval);
                    watcherFailed = true;
                    Signal();
                }
            }

            // Reset before looking, so that an event for anything the look misses starts a new wait
            Volatile.Write(ref firstEvent, 0);
            var current = TakeSnapshot(inputFolder, outputFolder);
            if (!IsSame(built, current))
            {
                built = current;
                stdout.WriteLine($"Rebuild #{++rebuilds}");
                Build(options, stdout, stderr);
            }
        }
    }

    /// <summary>
    /// Waits until there has been no change for as long as the debounce, but not much past <see cref="MaxWait"/> after
    /// the first change, so that a file that is written all the time can't hold up the rebuild. Always allows one
    /// debounce, because a long build can use up the limit while a burst of writes is still going on.
    /// </summary>
    /// <param name="signals">The cancellation, which ends the wait, and the change event, in that order.</param>
    private static void WaitForQuiet(WaitHandle[] signals, TimeSpan debounce, TimeSpan sinceFirstEvent)
    {
        var limit = MaxWait - sinceFirstEvent;
        if (limit < debounce)
        {
            limit = debounce;
        }

        var waited = Stopwatch.StartNew();
        var remaining = limit;
        while (remaining > TimeSpan.Zero
            && WaitHandle.WaitAny(signals, remaining < debounce ? remaining : debounce) == 1)
        {
            remaining = limit - waited.Elapsed;
        }
    }

    private static void Build(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
        }
        catch (Exception exception) when (exception is BuildException or IOException)
        {
            stderr.WriteLine(exception.Message);
        }
    }

    private static bool TryStart(FileSystemWatcher watcher, out string error)
    {
        try
        {
            watcher.EnableRaisingEvents = true;
            error = "";
            return true;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException or ArgumentException)
        {
            error = exception.Message;
            return false;
        }
    }

    /// <summary>What identifies a version of a file. Folders all have the default value.</summary>
    /// <remarks>
    /// An edit that keeps both the size and the modified time, such as a copy that preserves times, isn't noticed until
    /// something else changes. The event alone can't count as a change, because macOS also sends late and repeated ones.
    /// </remarks>
    private readonly record struct Stamp(DateTime Modified, DateTime Created, long Length);

    /// <summary>
    /// The state of everything in the input folder, by path, leaving out the output folder and the folders it is in,
    /// because a build creates those if they're missing. Other files in those folders are included.
    /// </summary>
    private static Dictionary<string, Stamp> TakeSnapshot(string inputFolder, string outputFolder)
    {
        var snapshot = new Dictionary<string, Stamp>(StringComparer.Ordinal);
        AddFolder(new DirectoryInfo(inputFolder));
        return snapshot;

        void AddFolder(DirectoryInfo folder)
        {
            try
            {
                foreach (var entry in folder.GetFileSystemInfos())
                {
                    if (!IsInFolder(entry.FullName, outputFolder))
                    {
                        AddEntry(entry);
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Deleted since its parent was listed, or unreadable, in which case the build reports it if it matters
            }
        }

        void AddEntry(FileSystemInfo entry)
        {
            if (entry is DirectoryInfo folder)
            {
                if (!IsInFolder(outputFolder, folder.FullName))
                {
                    snapshot[folder.FullName] = default;
                }

                if (folder.LinkTarget is null)
                {
                    AddFolder(folder);
                }

                return;
            }

            try
            {
                snapshot[entry.FullName] = new Stamp(entry.LastWriteTimeUtc, entry.CreationTimeUtc, ((FileInfo)entry).Length);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Deleted since the folder was listed
            }
        }
    }

    private static bool IsSame(Dictionary<string, Stamp> before, Dictionary<string, Stamp> after) =>
        before.Count == after.Count
        && after.All(entry => before.TryGetValue(entry.Key, out var stamp) && stamp == entry.Value);

    /// <summary>Whether a path is the folder itself or anything under it. Both must be full paths.</summary>
    private static bool IsInFolder(string path, string folder)
    {
        if (OperatingSystem.IsMacOS())
        {
            // macOS treats the composed and decomposed forms of a name, such as "é" and "e" + accent, as the same
            path = path.Normalize();
            folder = folder.Normalize();
        }

        // macOS and Windows normally ignore case, so "-o Build" can refer to a folder that is reported as "build"
        var comparison = OperatingSystem.IsLinux() ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        return path.StartsWith(folder, comparison)
            && (path.Length == folder.Length
                || Path.EndsInDirectorySeparator(folder)
                || path[folder.Length] == Path.DirectorySeparatorChar);
    }

    /// <summary>
    /// The full path with every symbolic link in it resolved, such as /var to /private/var, and no trailing slash.
    /// The end of the path doesn't have to exist.
    /// </summary>
    private static string ResolveLinks(string path, int depth = 0)
    {
        const int maxDepth = 40; // Only reached by links that form a loop

        var fullPath = Path.GetFullPath(path);
        var resolved = Path.GetPathRoot(fullPath)!;
        foreach (var name in fullPath[resolved.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var parent = resolved;
            resolved = Path.Combine(parent, name);
            if (depth < maxDepth && new DirectoryInfo(resolved).LinkTarget is { } target)
            {
                resolved = ResolveLinks(Path.Combine(parent, target), depth + 1);
            }
        }

        return resolved;
    }
}
