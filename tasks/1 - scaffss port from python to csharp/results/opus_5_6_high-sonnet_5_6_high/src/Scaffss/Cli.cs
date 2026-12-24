namespace Scaffss;

public static class Cli
{
    private const string Usage = "usage: scaffss -i <input-folder> -o <output-folder> [--watch] [-h]";

    private const string Options = """
        options:
          -i, --input-folder <folder>    The location of the input folder scaffss will use to build the site.
          -o, --output-folder <folder>   The location of the output folder scaffss will use to output the built site to.
                                         Everything already in it is deleted.
          --watch                        Watch the input folder and rebuild when it changes.
          -h, --help                     Show this help message and exit.
        """;

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? inputFolder = null;
        string? outputFolder = null;
        var watch = false;

        for (var index = 0; index < args.Length; index++)
        {
            var argument = args[index];
            switch (argument)
            {
                case "-h":
                case "--help":
                    stdout.WriteLine(Usage);
                    stdout.WriteLine();
                    stdout.WriteLine(Options);
                    return 0;

                case "--watch":
                    watch = true;
                    break;

                case "-i":
                case "--input-folder":
                case "-o":
                case "--output-folder":
                    // An empty value is rejected too: as an output folder it would mean the current directory.
                    var value = index + 1 < args.Length ? args[++index] : "";
                    if (value.Length == 0 || value.StartsWith('-'))
                    {
                        return UsageError(stderr, $"argument {argument}: expected a folder");
                    }

                    if (argument is "-i" or "--input-folder")
                    {
                        inputFolder = value;
                    }
                    else
                    {
                        outputFolder = value;
                    }

                    break;

                default:
                    return UsageError(stderr, $"unrecognised argument: {argument}");
            }
        }

        if (inputFolder is null)
        {
            return UsageError(stderr, "the argument -i/--input-folder is required");
        }

        if (outputFolder is null)
        {
            return UsageError(stderr, "the argument -o/--output-folder is required");
        }

        var options = new BuildOptions(inputFolder, outputFolder, watch);
        return options.Watch ? Watch(options, stdout, stderr) : BuildOnce(options, stdout, stderr);
    }

    private static int UsageError(TextWriter stderr, string message)
    {
        stderr.WriteLine(Usage);
        stderr.WriteLine($"scaffss: error: {message}");
        return 2;
    }

    private static int BuildOnce(BuildOptions options, TextWriter stdout, TextWriter stderr)
    {
        try
        {
            SiteBuilder.Build(options.InputFolder, options.OutputFolder, stdout);
            return 0;
        }
        catch (BuildException exception)
        {
            stderr.WriteLine(exception.Message);
            return 1;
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
}
