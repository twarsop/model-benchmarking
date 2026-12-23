namespace Scaffss;

public static class Cli
{
    private const int Success = 0;
    private const int BuildFailed = 1;
    private const int UsageError = 2;

    private const string Usage = "usage: scaffss -i <input-folder> -o <output-folder> [--watch] [-h]";

    private const string Help = Usage + """


        Builds a static site from a folder of pages and components.

        options:
          -i, --input-folder <folder>   The folder holding scaffold/, components/ and the optional config.json.
          -o, --output-folder <folder>  The folder the site is built to. Everything already in it is deleted.
          --watch                       Keep running and rebuild when the input folder changes.
          -h, --help                    Show this help and exit.
        """;

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? inputFolder = null;
        string? outputFolder = null;
        var watch = false;

        for (var i = 0; i < args.Length; i++)
        {
            var (name, value) = SplitOption(args[i]);
            switch (name)
            {
                case "-h" or "--help" when value is null:
                    stdout.WriteLine(Help);
                    return Success;

                case "--watch" when value is null:
                    watch = true;
                    break;

                case "-i" or "--input-folder" or "-o" or "--output-folder":
                    if (value is null && i + 1 < args.Length && !args[i + 1].StartsWith('-'))
                    {
                        value = args[++i];
                    }

                    if (string.IsNullOrEmpty(value))
                    {
                        return FailUsage(stderr, $"{name} needs a folder");
                    }

                    if (name is "-i" or "--input-folder")
                    {
                        inputFolder = value;
                    }
                    else
                    {
                        outputFolder = value;
                    }

                    break;

                default:
                    return FailUsage(stderr, $"unknown argument '{args[i]}'");
            }
        }

        if (inputFolder is null)
        {
            return FailUsage(stderr, "missing required argument -i/--input-folder");
        }

        if (outputFolder is null)
        {
            return FailUsage(stderr, "missing required argument -o/--output-folder");
        }

        var options = new BuildOptions(inputFolder, outputFolder, watch);
        return options.Watch ? Watch(options, stdout, stderr) : Build(options, stdout, stderr);
    }

    /// <summary>Splits <c>--option=value</c>; anything else is returned whole with no value.</summary>
    private static (string Name, string? Value) SplitOption(string arg)
    {
        var equals = arg.StartsWith("--", StringComparison.Ordinal) ? arg.IndexOf('=') : -1;
        return equals < 0 ? (arg, null) : (arg[..equals], arg[(equals + 1)..]);
    }

    private static int Build(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
            return Success;
        }
        catch (BuildException exception)
        {
            stderr.WriteLine(exception.Message);
            return BuildFailed;
        }
    }

    private static int Watch(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        using var cancellation = new CancellationTokenSource();
        ConsoleCancelEventHandler onCancel = (_, e) =>
        {
            e.Cancel = true;
            cancellation.Cancel();
        };

        Console.CancelKeyPress += onCancel;
        try
        {
            return Watcher.Run(options, stdout, stderr, cancellation.Token);
        }
        finally
        {
            Console.CancelKeyPress -= onCancel;
        }
    }

    private static int FailUsage(TextWriter stderr, string message)
    {
        stderr.WriteLine(Usage);
        stderr.WriteLine($"scaffss: error: {message}");
        return UsageError;
    }
}
