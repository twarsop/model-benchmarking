namespace Scaffss;

public static class Watcher
{
    private static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(200);

    public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token) =>
        Run(options, stdout, stderr, token, DefaultDebounce);

    internal static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token, TimeSpan debounce)
    {
        var input = Path.GetFullPath(options.InputFolder);
        if (!Directory.Exists(input))
        {
            stderr.WriteLine($"Input folder not found: {options.InputFolder}");
            return 1;
        }

        var output = Path.GetFullPath(options.OutputFolder);

        // The watcher is started before the initial build so that no change can be missed between the two.
        // Output changes are ignored, so the build itself doesn't trigger anything.
        using var signal = new ManualResetEventSlim(false);
        List<string> outputRoots = ResolveCandidates(output);

        void OnEvent(string? path)
        {
            if (path != null && IsUnderAny(path, outputRoots))
            {
                return;
            }

            signal.Set();
        }

        using var watcher = new FileSystemWatcher(input)
        {
            IncludeSubdirectories = true,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size | NotifyFilters.CreationTime,
            InternalBufferSize = 64 * 1024,
        };
        watcher.Created += (_, e) => OnEvent(e.FullPath);
        watcher.Changed += (_, e) => OnEvent(e.FullPath);
        watcher.Deleted += (_, e) => OnEvent(e.FullPath);
        watcher.Renamed += (_, e) => OnEvent(e.FullPath);
        watcher.Error += (_, _) => signal.Set();

        watcher.EnableRaisingEvents = true;
        BuildSafely(options, stdout, stderr);
        outputRoots = ResolveCandidates(output);

        var rebuild = 0;
        try
        {
            while (!token.IsCancellationRequested)
            {
                signal.Wait(token);

                // Debounce: restart the quiet period on every new event.
                while (true)
                {
                    signal.Reset();
                    if (!signal.Wait(debounce, token))
                    {
                        break;
                    }
                }

                // Events arriving from here on set the signal and schedule exactly one more build.
                rebuild++;
                stdout.WriteLine($"Rebuild #{rebuild}");
                BuildSafely(options, stdout, stderr);
            }
        }
        catch (OperationCanceledException)
        {
        }

        watcher.EnableRaisingEvents = false;
        return 0;
    }

    private static void BuildSafely(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
        }
        catch (Exception ex) when (ex is BuildException or IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine(ex.Message);
        }
    }

    private static bool IsUnderAny(string path, List<string> roots)
    {
        foreach (var candidate in ResolveCandidates(path))
        {
            foreach (var root in roots)
            {
                if (candidate.Equals(root, StringComparison.Ordinal)
                    || candidate.StartsWith(root + Path.DirectorySeparatorChar, StringComparison.Ordinal))
                {
                    return true;
                }
            }
        }

        return false;
    }

    /// <summary>The normalised full path plus the same path with symlinks (e.g. /var to /private/var) resolved.</summary>
    private static List<string> ResolveCandidates(string path)
    {
        var full = Path.TrimEndingDirectorySeparator(Path.GetFullPath(path));
        var result = new List<string> { full };
        var resolved = ResolveSymlinks(full);
        if (resolved != full)
        {
            result.Add(resolved);
        }

        return result;
    }

    private static string ResolveSymlinks(string fullPath)
    {
        var root = Path.GetPathRoot(fullPath) ?? "";
        var current = root;
        foreach (var part in fullPath[root.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            current = Path.Combine(current, part);
            try
            {
                var info = new FileInfo(current);
                if (info.LinkTarget != null && info.ResolveLinkTarget(true) is { } target)
                {
                    current = target.FullName;
                }
            }
            catch (IOException)
            {
            }
            catch (UnauthorizedAccessException)
            {
            }
        }

        return Path.TrimEndingDirectorySeparator(current);
    }
}
