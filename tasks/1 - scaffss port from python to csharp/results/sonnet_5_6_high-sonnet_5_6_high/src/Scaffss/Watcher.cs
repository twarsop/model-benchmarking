using System.Text;

namespace Scaffss;

/// <summary>Builds the site, then rebuilds it whenever something in the input folder changes.</summary>
public static class Watcher
{
    private static readonly TimeSpan DefaultDebounce = TimeSpan.FromMilliseconds(200);

    // The default filesystems on macOS and Windows ignore case.
    private static readonly StringComparison PathComparison =
        OperatingSystem.IsMacOS() || OperatingSystem.IsWindows()
            ? StringComparison.OrdinalIgnoreCase
            : StringComparison.Ordinal;

    public static int Run(BuildOptions options, TextWriter stdout, TextWriter stderr, CancellationToken token) =>
        Run(options, stdout, stderr, token, DefaultDebounce);

    /// <summary>
    /// Watches until <paramref name="token"/> is cancelled, then returns 0. A rebuild starts once
    /// <paramref name="debounce"/> has passed with no new change.
    /// </summary>
    public static int Run(
        BuildOptions options,
        TextWriter stdout,
        TextWriter stderr,
        CancellationToken token,
        TimeSpan debounce)
    {
        if (!Directory.Exists(options.InputFolder))
        {
            stderr.WriteLine($"Input folder not found: {options.InputFolder}");
            return 1;
        }

        if (string.IsNullOrEmpty(options.OutputFolder))
        {
            stderr.WriteLine("The output folder must not be empty");
            return 1;
        }

        // Stays signalled until waited on, so changes made during a build lead to exactly one more.
        using var changed = new AutoResetEvent(false);
        FileSystemWatcher watcher;
        try
        {
            // Started before the initial build, so that nothing changed during it is missed.
            watcher = Watch(options, changed, stderr);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException or ArgumentException)
        {
            stderr.WriteLine($"Cannot watch {options.InputFolder}: {e.Message}");
            return 1;
        }

        using (watcher)
        {
            // Every build runs on this thread, so two can never overlap.
            Build(options, stdout, stderr);

            // WaitAny prefers the lowest index, so cancellation (0) wins over a change (1).
            WaitHandle[] handles = [token.WaitHandle, changed];
            var rebuilds = 0;
            while (WaitHandle.WaitAny(handles) == 1)
            {
                int signalled;
                do
                {
                    signalled = WaitHandle.WaitAny(handles, debounce);
                }
                while (signalled == 1);

                if (signalled == 0)
                {
                    break;
                }

                stdout.WriteLine($"Rebuild #{++rebuilds}");
                Build(options, stdout, stderr);
            }
        }

        return 0;
    }

    private static void Build(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
        }
        catch (Exception e) when (e is BuildException or IOException or UnauthorizedAccessException)
        {
            stderr.WriteLine(e.Message);
        }
    }

    private static FileSystemWatcher Watch(BuildOptions options, AutoResetEvent changed, TextWriter stderr)
    {
        // Created up front: otherwise a missing parent of an output folder inside the input folder
        // would be created by the first build and count as a change.
        try
        {
            Directory.CreateDirectory(options.OutputFolder);
        }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException)
        {
            // The build reports this.
        }

        var outputFolder = Comparable(RealPath(options.OutputFolder));
        var watcher = new FileSystemWatcher(RealPath(options.InputFolder))
        {
            IncludeSubdirectories = true,
            InternalBufferSize = 64 * 1024,
            NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName
                | NotifyFilters.LastWrite | NotifyFilters.Size,
        };

        void Signal()
        {
            try
            {
                changed.Set();
            }
            catch (ObjectDisposedException)
            {
                // A last event arriving while the watcher shuts down.
            }
        }

        void OnChange(object sender, FileSystemEventArgs e)
        {
            if (!IsWithin(e.FullPath, outputFolder))
            {
                Signal();
            }
        }

        watcher.Created += OnChange;
        watcher.Changed += OnChange;
        watcher.Deleted += OnChange;
        watcher.Renamed += (_, e) =>
        {
            // Moving something into or out of the output folder still changes the input.
            if (!IsWithin(e.OldFullPath, outputFolder) || !IsWithin(e.FullPath, outputFolder))
            {
                Signal();
            }
        };
        watcher.Error += (_, e) =>
        {
            // Usually a buffer overflow: events were lost, so rebuild to be safe.
            stderr.WriteLine($"Watch error: {e.GetException().Message}");
            Signal();
        };

        try
        {
            watcher.EnableRaisingEvents = true;
        }
        catch
        {
            watcher.Dispose();
            throw;
        }

        return watcher;
    }

    private static bool IsWithin(string path, string folder)
    {
        var candidate = Comparable(path);
        return candidate.Equals(folder, PathComparison)
            || candidate.StartsWith(folder + Path.DirectorySeparatorChar, PathComparison);
    }

    // macOS also treats composed and decomposed forms of a name (é) as the same file.
    private static string Comparable(string path)
    {
        var trimmed = Path.TrimEndingDirectorySeparator(path);
        return OperatingSystem.IsMacOS() ? trimmed.Normalize(NormalizationForm.FormC) : trimmed;
    }

    // The full path with every symlink followed (/var is /private/var on macOS).
    // Parts that do not exist are kept as they are.
    private static string RealPath(string path, int depth = 0)
    {
        var full = Path.GetFullPath(path);
        var real = Path.GetPathRoot(full)!;
        foreach (var part in full[real.Length..].Split(Path.DirectorySeparatorChar, StringSplitOptions.RemoveEmptyEntries))
        {
            real = Path.Combine(real, part);

            // The depth limit stops a cycle of links.
            if (depth < 32 && new DirectoryInfo(real).LinkTarget is { } target)
            {
                real = RealPath(Path.GetFullPath(target, Path.GetDirectoryName(real)!), depth + 1);
            }
        }

        return real;
    }
}
