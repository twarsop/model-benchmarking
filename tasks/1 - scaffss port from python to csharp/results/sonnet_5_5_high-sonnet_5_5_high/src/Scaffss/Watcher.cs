using System.Diagnostics;

namespace Scaffss;

/// <summary>
/// Watch mode: builds once, then rebuilds (debounced, one build at a time) whenever something under the input
/// folder changes, until the cancellation token fires.
/// </summary>
public static class Watcher
{
    /// <summary>How long the input folder must stay quiet before a rebuild starts.</summary>
    public static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(200);

    public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token) =>
        Run(options, stdout, stderr, token, DefaultDebounce);

    public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token, TimeSpan debounce)
    {
        if (!Directory.Exists(options.InputFolder))
        {
            // Nothing to watch: let the builder produce its usual error.
            return BuildOnce(options, stdout, stderr) ? 0 : 1;
        }

        var state = new WatchState(options.OutputFolder);
        using var watcher = CreateWatcher(options.InputFolder, state);

        // The watcher is live before the first build, so a change made during or after it is never lost.
        // Anything the first build itself writes lands in the output folder, which is ignored.
        watcher.EnableRaisingEvents = true;
        BuildOnce(options, stdout, stderr);

        var rebuilds = 0;

        while (!token.IsCancellationRequested)
        {
            if (!state.WaitForQuiet(debounce, token))
            {
                break;
            }

            rebuilds++;
            stdout.WriteLine($"Rebuild #{rebuilds}");
            BuildOnce(options, stdout, stderr);
        }

        return 0;
    }

    private static bool BuildOnce(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
            return true;
        }
        catch (Exception ex) when (ex is BuildException or IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine(ex.Message);
            return false;
        }
    }

    private static FileSystemWatcher CreateWatcher(string inputFolder, WatchState state)
    {
        var watcher = new FileSystemWatcher(Path.GetFullPath(inputFolder))
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size,
            InternalBufferSize = 64 * 1024,
        };

        watcher.Created += (_, e) => state.OnEvent(e.FullPath, null);
        watcher.Deleted += (_, e) => state.OnEvent(e.FullPath, null);
        watcher.Changed += (_, e) => state.OnEvent(e.FullPath, null, isChange: true);
        watcher.Renamed += (_, e) => state.OnEvent(e.FullPath, e.OldFullPath);
        // A buffer overflow (or similar) means events were lost, so assume something changed.
        watcher.Error += (_, _) => state.Signal();
        return watcher;
    }

    /// <summary>Collects events, drops the ones for the output folder and implements the debounce.</summary>
    private sealed class WatchState
    {
        private static readonly StringComparison PathComparison =
            OperatingSystem.IsMacOS() || OperatingSystem.IsWindows() ? StringComparison.OrdinalIgnoreCase : StringComparison.Ordinal;

        private readonly object _gate = new();
        private readonly ManualResetEventSlim _pending = new(false);
        private readonly string[] _ignoredFolders;
        private long _lastEvent;

        public WatchState(string outputFolder)
        {
            var full = Normalise(Path.GetFullPath(outputFolder));
            var real = Normalise(ResolveLinks(full));
            _ignoredFolders = string.Equals(full, real, PathComparison) ? [full] : [full, real];
        }

        public void OnEvent(string path, string? oldPath, bool isChange = false)
        {
            if (IsIgnored(path) && (oldPath == null || IsIgnored(oldPath)))
            {
                return;
            }

            // A directory's own timestamp changing (e.g. a build creating the output folder inside it) is
            // not a content change; the create/delete/rename events cover the structure.
            if (isChange && Directory.Exists(path))
            {
                return;
            }

            Signal();
        }

        public void Signal()
        {
            lock (_gate)
            {
                _lastEvent = Stopwatch.GetTimestamp();
                _pending.Set();
            }
        }

        /// <summary>
        /// Blocks until an event has happened and then nothing more for <paramref name="debounce"/>; consumes the
        /// pending state and returns true. Returns false if the token is cancelled first.
        /// </summary>
        public bool WaitForQuiet(TimeSpan debounce, CancellationToken token)
        {
            try
            {
                _pending.Wait(token);
            }
            catch (OperationCanceledException)
            {
                return false;
            }

            while (true)
            {
                TimeSpan remaining;
                lock (_gate)
                {
                    remaining = debounce - Stopwatch.GetElapsedTime(_lastEvent);
                    if (remaining <= TimeSpan.Zero)
                    {
                        // Reset under the lock so an event arriving right after this schedules the next build.
                        _pending.Reset();
                        return !token.IsCancellationRequested;
                    }
                }

                if (token.WaitHandle.WaitOne(remaining))
                {
                    return false;
                }
            }
        }

        private bool IsIgnored(string path)
        {
            var normalised = Normalise(path);
            foreach (var folder in _ignoredFolders)
            {
                if (normalised.Equals(folder, PathComparison) ||
                    (normalised.Length > folder.Length &&
                     normalised.StartsWith(folder, PathComparison) &&
                     IsSeparator(normalised[folder.Length])))
                {
                    return true;
                }
            }

            return false;
        }

        private static bool IsSeparator(char c) => c == Path.DirectorySeparatorChar || c == Path.AltDirectorySeparatorChar;

        private static string Normalise(string path)
        {
            var full = Path.GetFullPath(path);
            return Path.TrimEndingDirectorySeparator(full);
        }

        /// <summary>
        /// Resolves symbolic links in the existing part of a path (e.g. /var -> /private/var on macOS), since
        /// file system events report real paths. The part that does not exist yet is kept as is.
        /// </summary>
        private static string ResolveLinks(string path)
        {
            try
            {
                var root = Path.GetPathRoot(path) ?? string.Empty;
                var current = root;
                var rest = path[root.Length..].Split(
                    [Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar],
                    StringSplitOptions.RemoveEmptyEntries);

                foreach (var part in rest)
                {
                    current = Path.Combine(current, part);
                    var info = new DirectoryInfo(current);
                    if (info.Exists && info.LinkTarget != null)
                    {
                        var target = info.ResolveLinkTarget(returnFinalTarget: true);
                        if (target != null)
                        {
                            current = target.FullName;
                        }
                    }
                }

                return current;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or NotSupportedException)
            {
                return path;
            }
        }
    }
}
