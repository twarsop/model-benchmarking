namespace Scaffss;

/// <summary>Builds the site, then rebuilds it whenever the input folder changes.</summary>
/// <remarks>
/// A file system event only says that something may have changed. The site is rebuilt when the input folder
/// differs from what it held just before the last build, so late events (macOS delivers some from before the
/// watcher started) and events caused by writing the output rebuild nothing.
/// </remarks>
public static class Watcher
{
    private static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(200);

    public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token) =>
        Run(options, stdout, stderr, token, DefaultDebounce);

    /// <summary>Watches until <paramref name="token"/> is cancelled.</summary>
    /// <param name="debounce">How long there must be no new event before rebuilding.</param>
    /// <returns>0 once cancelled, or 1 if there is no input folder to watch.</returns>
    public static int Run(
        BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token, TimeSpan debounce)
    {
        if (!Directory.Exists(options.InputFolder))
        {
            stderr.WriteLine($"Input folder not found: {options.InputFolder}");
            return 1;
        }

        var inputFolder = PathOnDisk(options.InputFolder);
        // Both spellings, as the output folder may itself be a link.
        string[] outputPaths = [Path.GetFullPath(options.OutputFolder), PathOnDisk(options.OutputFolder)];
        bool IsOutput(string path) => outputPaths.Any(output => IsSameOrUnder(path, output));

        // Not disposed: an event still in flight as Run returns may yet release it.
        var events = new SemaphoreSlim(0);
        var eventsLost = 0;

        using var watcher = new FileSystemWatcher(inputFolder)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite
                | NotifyFilters.Size | NotifyFilters.CreationTime | NotifyFilters.Attributes | NotifyFilters.Security,
            InternalBufferSize = 64 * 1024,
        };

        void OnEvent(object sender, FileSystemEventArgs e)
        {
            if (!IsOutput(e.FullPath))
            {
                events.Release();
            }
        }

        watcher.Created += OnEvent;
        watcher.Changed += OnEvent;
        watcher.Deleted += OnEvent;
        watcher.Renamed += (_, e) =>
        {
            if (!IsOutput(e.OldFullPath) || !IsOutput(e.FullPath))
            {
                events.Release();
            }
        };
        watcher.Error += (_, _) =>
        {
            Interlocked.Exchange(ref eventsLost, 1);
            events.Release();
        };
        watcher.EnableRaisingEvents = true;

        // Taken before each build, so that an edit made during the build is seen as a change after it.
        var built = Snapshot(inputFolder, outputPaths);
        Build(options, stdout, stderr);

        // One check without an event, for an edit made before the watcher was fully active.
        events.Release();

        var rebuilds = 0;
        try
        {
            while (true)
            {
                events.Wait(token);
                while (events.Wait(debounce, token))
                {
                }

                var current = Snapshot(inputFolder, outputPaths);
                if (Interlocked.Exchange(ref eventsLost, 0) == 0 && current.SetEquals(built))
                {
                    continue;
                }

                built = current;
                stdout.WriteLine($"Rebuild #{++rebuilds}");
                Build(options, stdout, stderr);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return 0;
        }
    }

    private static void Build(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
        }
        catch (Exception exception) when (exception is BuildException or IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine(exception.Message);
        }
    }

    // Every file and folder in the input folder, apart from the output, with what changes when it is edited.
    private static HashSet<(string Path, long Length, DateTime Modified, DateTime Created, int Mode)> Snapshot(
        string inputFolder, string[] outputPaths)
    {
        var entries = new HashSet<(string, long, DateTime, DateTime, int)>();
        var pending = new Stack<DirectoryInfo>([new DirectoryInfo(inputFolder)]);
        while (pending.TryPop(out var directory))
        {
            try
            {
                foreach (var entry in directory.EnumerateFileSystemInfos())
                {
                    if (outputPaths.Any(output => IsSameOrUnder(entry.FullName, output)))
                    {
                        continue;
                    }

                    var mode = OperatingSystem.IsWindows() ? 0 : (int)entry.UnixFileMode;
                    if (entry is FileInfo file)
                    {
                        entries.Add((file.FullName, file.Length, file.LastWriteTimeUtc, file.CreationTimeUtc, mode));
                        continue;
                    }

                    if (entry.LinkTarget is null)
                    {
                        pending.Push((DirectoryInfo)entry);
                    }

                    // A folder's times change when the output inside it is rewritten, so they are left out.
                    // So are the output's parent folders, which the build itself may create.
                    if (!outputPaths.Any(output => IsSameOrUnder(output, entry.FullName)))
                    {
                        entries.Add((entry.FullName, -1, default, default, mode));
                    }
                }
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                // Removed or locked while being read. Whatever changes it next raises another event.
            }
        }

        return entries;
    }

    // Case matters here, as PathOnDisk has already given names the case they have on disk.
    private static bool IsSameOrUnder(string path, string folder)
    {
        path = Path.TrimEndingDirectorySeparator(path);
        folder = Path.TrimEndingDirectorySeparator(folder);
        return path == folder
            || path.StartsWith(Path.EndsInDirectorySeparator(folder) ? folder : folder + Path.DirectorySeparatorChar,
                StringComparison.Ordinal);
    }

    // The full path with links followed (on macOS /var is one) and names in the case they have on disk,
    // which is how events report them. Parts which don't exist yet are kept as given.
    private static string PathOnDisk(string path)
    {
        var full = Path.GetFullPath(path);
        var result = Path.GetPathRoot(full)!;
        foreach (var name in full[result.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            var next = Path.Combine(result, NameOnDisk(result, name));
            try
            {
                var target = new DirectoryInfo(next).ResolveLinkTarget(returnFinalTarget: true);
                result = target is null ? next : PathOnDisk(target.FullName);
            }
            catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
            {
                result = next;
            }
        }

        return result;
    }

    private static string NameOnDisk(string folder, string name)
    {
        try
        {
            if (Path.Exists(Path.Combine(folder, name)))
            {
                var names = Directory.EnumerateFileSystemEntries(folder).Select(Path.GetFileName).ToList();
                if (!names.Contains(name))
                {
                    // It exists under another case, so the volume ignores case.
                    return names.FirstOrDefault(n => string.Equals(n, name, StringComparison.OrdinalIgnoreCase)) ?? name;
                }
            }
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // A folder which can't be listed: keep the name as given.
        }

        return name;
    }
}
