namespace Scaffss;

public static class Cli
{
    private const string Usage = "usage: scaffss [-h] -i INPUT_FOLDER -o OUTPUT_FOLDER [--watch]";

    private const string Help = Usage + """


        options:
          -h, --help            show this help message and exit
          -i, --input-folder INPUT_FOLDER
                                the input folder to build the site from
          -o, --output-folder OUTPUT_FOLDER
                                the folder to write the built site to (its contents are deleted first)
          --watch               watch the input folder and rebuild on changes
        """;

    public static int Run(string[] args, TextWriter stdout, TextWriter stderr)
    {
        string? inputFolder = null;
        string? outputFolder = null;
        var watch = false;

        for (var i = 0; i < args.Length; i++)
        {
            var name = args[i];
            string? value = null;

            // --input-folder=path
            var equals = name.IndexOf('=');
            if (name.StartsWith("--", StringComparison.Ordinal) && equals >= 0)
            {
                value = name[(equals + 1)..];
                name = name[..equals];
            }

            switch (name)
            {
                case "-h" or "--help" when value is null:
                    stdout.WriteLine(Help);
                    return 0;

                case "--watch" when value is null:
                    watch = true;
                    break;

                case "-i" or "--input-folder" or "-o" or "--output-folder":
                    if (value is null)
                    {
                        if (i + 1 >= args.Length || (args[i + 1].Length > 1 && args[i + 1][0] == '-'))
                        {
                            return UsageError(stderr, $"argument {name}: expected one argument");
                        }

                        value = args[++i];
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
                    return UsageError(stderr, $"unrecognized argument: {args[i]}");
            }
        }

        if (inputFolder is null)
        {
            return UsageError(stderr, "the -i/--input-folder argument is required");
        }

        if (outputFolder is null)
        {
            return UsageError(stderr, "the -o/--output-folder argument is required");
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
        catch (BuildException e)
        {
            stderr.WriteLine(e.Message);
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
